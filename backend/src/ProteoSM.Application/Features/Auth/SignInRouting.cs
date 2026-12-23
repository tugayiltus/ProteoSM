using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Auth;

public enum SignInRouteKind
{
    /// <summary>The first provider is the one to use; the others are the authorised alternatives of the domain.</summary>
    Provider,

    /// <summary>The user picks; nothing starts on its own, not even a single entry.</summary>
    Choice,

    /// <summary>No provider can sign this name in.</summary>
    None,
}

/// <summary>What the login page may know about a provider before anyone signed in.</summary>
public sealed record PublicProvider(Guid Id, AuthProviderType Type, string DisplayName);

public sealed record SignInRoute(SignInRouteKind Kind, IReadOnlyList<PublicProvider> Providers);

public sealed record RouteSignInCommand(string Identifier);

internal sealed class RouteSignInValidator : AbstractValidator<RouteSignInCommand>
{
    public RouteSignInValidator() => RuleFor(c => c.Identifier).NotEmpty().MaximumLength(User.EmailMaxLength);
}

public sealed class RouteSignInHandler(IValidator<RouteSignInCommand> validator, SignInRouting routing)
{
    public async Task<SignInRoute> HandleAsync(RouteSignInCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        return await routing.RouteAsync(command.Identifier, cancellationToken);
    }
}

public sealed class ListSignInProvidersHandler(SignInRouting routing)
{
    public Task<List<PublicProvider>> HandleAsync(CancellationToken cancellationToken) => routing.EnabledAsync(cancellationToken);
}

/// <summary>
/// Decides from the email domain which provider signs a name in and who may use a local password (ADR-0063). Routing
/// never reads <c>users</c>, so its answer cannot tell whether an account exists.
/// </summary>
public sealed class SignInRouting(IAppDbContext db)
{
    public async Task<SignInRoute> RouteAsync(string identifier, CancellationToken cancellationToken)
    {
        var enabled = await EnabledAsync(cancellationToken);
        if (EmailDomain.Of(identifier) is { } domain)
        {
            var mappings = await db.AuthProviderDomains.AsNoTracking().Where(d => d.Domain == domain).ToListAsync(cancellationToken);
            var mapped = enabled.FindAll(p => mappings.Exists(d => d.ProviderId == p.Id));
            if (mapped.Count > 0)
            {
                var main = mapped.Find(p => mappings.Exists(d => d.ProviderId == p.Id && d.IsDefault));
                return main is null ? new(SignInRouteKind.Choice, mapped) : new(SignInRouteKind.Provider, [main, .. mapped.Where(p => p != main)]);
            }

            if (mappings.Count > 0)
            {
                // No other provider may sign this domain in; its users keep their local passwords while Local is on.
                enabled = enabled.FindAll(p => p.Type == AuthProviderType.Local);
            }
        }

        var kind = enabled.Count switch
        {
            0 => SignInRouteKind.None,
            1 => SignInRouteKind.Provider,
            _ => SignInRouteKind.Choice,
        };
        return new(kind, enabled);
    }

    public Task<List<PublicProvider>> EnabledAsync(CancellationToken cancellationToken) =>
        db.AuthProviders.AsNoTracking()
            .Where(p => p.IsEnabled)
            .OrderBy(p => p.DisplayOrder).ThenBy(p => p.Id)
            .Select(p => new PublicProvider(p.Id, p.Type, p.DisplayName))
            .ToListAsync(cancellationToken);

    /// <summary>Admins always may (emergency sign-in); others while Local is on and no enabled provider has their domain.</summary>
    public async Task<bool> UsesLocalPasswordAsync(string email, UserRole role, CancellationToken cancellationToken)
    {
        if (role == UserRole.Admin)
        {
            return true;
        }

        var domain = EmailDomain.Of(email);
        return await db.AuthProviders.AnyAsync(p => p.Id == AuthProvider.LocalId && p.IsEnabled, cancellationToken)
            && !await db.AuthProviderDomains.AnyAsync(d => d.Domain == domain && db.AuthProviders.Any(p => p.Id == d.ProviderId && p.IsEnabled), cancellationToken);
    }

    /// <summary>Active users who would sign in locally once Local is on, but have no password yet.</summary>
    public async Task<List<Guid>> LocalUsersWithoutPasswordAsync(CancellationToken cancellationToken)
    {
        var domains = await db.AuthProviderDomains
            .Where(d => db.AuthProviders.Any(p => p.Id == d.ProviderId && p.IsEnabled))
            .Select(d => d.Domain)
            .ToListAsync(cancellationToken);
        var users = await db.Users
            .Where(u => u.IsActive && u.PasswordHash == string.Empty)
            .Select(u => new { u.Id, u.Email, u.Role })
            .ToListAsync(cancellationToken);
        return [.. users.Where(u => u.Role == UserRole.Admin || EmailDomain.Of(u.Email) is not { } domain || !domains.Contains(domain)).Select(u => u.Id)];
    }
}
