using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <param name="AlternativesConfirmed">The admin accepts that another provider of the same domain may lack its MFA.</param>
/// <param name="MoveDefaults">Takes a domain default over from the provider that has it; that one becomes an alternative.</param>
public sealed record SetAuthProviderDomainsCommand(Guid Id, uint Version, IReadOnlyList<ProviderDomainValue>? Domains, bool AlternativesConfirmed, bool MoveDefaults);

/// <summary>Replaces the email domains of a provider. A domain has at most one default provider, enabled or not (ADR-0063).</summary>
public sealed class SetAuthProviderDomainsHandler(IAppDbContext db, AuthProviderStore store, IAuditLog audit, TimeProvider clock)
{
    private const string DefaultTakenMessage = "Another provider is the default of this domain.";

    public async Task<AuthProviderDto> HandleAsync(SetAuthProviderDomainsCommand command, CancellationToken cancellationToken)
    {
        if (command.Domains is not { } requested || requested.Any(d => d is null))
        {
            throw AuthProviderRules.Invalid(nameof(command.Domains), ErrorCodes.Required);
        }

        AuthProvider? saved = null;
        await db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            var provider = await store.LoadAsync(command.Id, command.Version, ct);
            AuthProviderStore.EnsureNotBuiltIn(provider);
            var wanted = requested.Select(d => new ProviderDomainValue(Normalize(d.Domain), d.IsDefault)).ToList();
            var names = wanted.ConvertAll(d => d.Domain);
            var others = await db.AuthProviders.Include(p => p.Domains).Where(p => p.Id != provider.Id && p.Domains.Any(d => names.Contains(d.Domain))).ToListAsync(ct);
            var before = AuthProviderMapping.ToValues(provider);
            var confirmed = names.Where(name => before.TrueForAll(d => d.Domain != name) && others.Exists(o => o.Domains.Any(d => d.Domain == name))).Distinct().ToList();

            // The old default gives the domain up in a save of its own: the index allows one default at any moment.
            var defaults = wanted.Where(d => d.IsDefault).Select(d => d.Domain).ToHashSet(StringComparer.Ordinal);
            var losing = others.FindAll(o => o.Domains.Any(d => d.IsDefault && defaults.Contains(d.Domain)));
            if (losing.Count > 0 && !command.MoveDefaults)
            {
                throw new DomainException(ErrorCodes.AuthProviderDomainDefaultTaken, DefaultTakenMessage);
            }

            if (confirmed.Count > 0 && !command.AlternativesConfirmed)
            {
                throw new DomainException(ErrorCodes.AuthProviderAlternativeNotConfirmed, "A second provider of a domain needs the confirmation of the admin.");
            }

            foreach (var other in losing)
            {
                var old = AuthProviderMapping.ToValues(other);
                other.SetDomains(old.ConvertAll(d => d with { IsDefault = d.IsDefault && !defaults.Contains(d.Domain) }), clock.GetUtcNow());
                Record(other, old, []);
            }

            await db.SaveChangesAsync(ct);
            provider.SetDomains(wanted, clock.GetUtcNow());
            Record(provider, before, confirmed);
            await db.SaveTranslatingDuplicateAsync(ErrorCodes.AuthProviderDomainDefaultTaken, DefaultTakenMessage, ct);
            saved = provider;
        }, cancellationToken);
        return store.ToDto(saved!);
    }

    private static string Normalize(string? domain) =>
        (domain is null ? null : EmailDomain.Normalize(domain)) ?? throw new DomainException(ErrorCodes.AuthProviderDomainInvalid, "This is not a valid email domain.");

    private void Record(AuthProvider provider, List<ProviderDomainValue> before, List<string> confirmedAlternatives) =>
        audit.Record(AuditActions.AuthProviderDomainsChanged, AuditEntityTypes.AuthProvider, provider.Id,
            new { Domains = before }, new { Domains = AuthProviderMapping.ToValues(provider), ConfirmedAlternatives = confirmedAlternatives });
}
