using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>
/// Turns an identity that a provider has verified into a ProteoSM session (ADR-0063): a known identity signs in as its
/// user, an unknown one is linked to the user with the same email under strict rules, else an employee is created. Names
/// and email follow the directory; role, organization and any local password stay. Every refusal throws
/// <see cref="AuthenticationFailedException"/> and is audited with its reason, which the user never sees.
/// </summary>
public sealed class DirectorySignInHandler(IAppDbContext db, IAuditLog audit, TimeProvider clock)
{
    public const string ReasonProvider = "provider_disabled";
    public const string ReasonIdentity = "identity_incomplete";
    public const string ReasonDomain = "domain_not_allowed";
    public const string ReasonUser = "user_cannot_sign_in";
    public const string ReasonEmail = "email_in_use";
    public const string ReasonLink = "link_not_allowed";

    private enum DomainStanding
    {
        Refused,
        Default,
        Alternative,
        Unmapped,
    }

    private sealed record ProviderInfo(string DisplayName, AuthProviderType Type);

    public async Task<SessionUser> HandleAsync(DirectoryIdentity identity, CancellationToken cancellationToken)
    {
        // The database, not the caller, says whether this provider may sign anyone in at this moment.
        var provider = await db.AuthProviders
            .Where(p => p.Id == identity.ProviderId && p.IsEnabled)
            .Select(p => new ProviderInfo(p.DisplayName, p.Type))
            .SingleOrDefaultAsync(cancellationToken);
        if (provider is null)
        {
            throw await RefuseAsync(userId: null, identity, provider, ReasonProvider, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(identity.SubjectId) || identity.SubjectId.Length > ExternalIdentity.SubjectMaxLength)
        {
            throw await RefuseAsync(userId: null, identity, provider, ReasonIdentity, cancellationToken);
        }

        // Known identities pass the same check, so choosing another provider by hand never gets around the domain policy.
        var standing = await StandingAsync(identity, provider.Type, cancellationToken);
        if (standing == DomainStanding.Refused)
        {
            throw await RefuseAsync(userId: null, identity, provider, ReasonDomain, cancellationToken);
        }

        var known = await FindKnownAsync(identity, cancellationToken);
        SessionUser? session = null;
        (Guid UserId, string Reason)? refusal = null;
        if (known is null)
        {
            // First sign-ins run one at a time: two at once must not create two users or use one permission twice.
            // A refusal is written after the transaction, which would take its audit record back.
            await db.RunSerializedAsync(
                SerializationLocks.IdentityLink,
                async token =>
                {
                    known = await FindKnownAsync(identity, token);
                    if (known is null)
                    {
                        (session, refusal) = await LinkOrCreateAsync(identity, provider, standing, token);
                    }
                },
                cancellationToken);
        }

        if (refusal is { } refused)
        {
            throw await RefuseAsync(refused.UserId, identity, provider, refused.Reason, cancellationToken);
        }

        return session ?? await SignInKnownAsync(known!, identity, provider, cancellationToken);
    }

    /// <summary>
    /// A domain that any provider has, enabled or not, is open only to the providers mapped to it. A domain no one has is
    /// open to LDAP, whose directory is the company's own, and closed to OpenID Connect, whose tokens can name any domain.
    /// </summary>
    private async Task<DomainStanding> StandingAsync(DirectoryIdentity identity, AuthProviderType type, CancellationToken cancellationToken)
    {
        if (EmailDomain.Of(identity.Email) is not { } domain)
        {
            return DomainStanding.Refused;
        }

        var mappings = await db.AuthProviderDomains.AsNoTracking().Where(d => d.Domain == domain).ToListAsync(cancellationToken);
        if (mappings.Count == 0)
        {
            return type == AuthProviderType.Ldap ? DomainStanding.Unmapped : DomainStanding.Refused;
        }

        return mappings.Find(d => d.ProviderId == identity.ProviderId) switch
        {
            null => DomainStanding.Refused,
            { IsDefault: true } => DomainStanding.Default,
            _ => DomainStanding.Alternative,
        };
    }

    private Task<ExternalIdentity?> FindKnownAsync(DirectoryIdentity identity, CancellationToken cancellationToken) =>
        db.ExternalIdentities.SingleOrDefaultAsync(i => i.AuthorityKey == identity.AuthorityKey && i.SubjectId == identity.SubjectId, cancellationToken);

    private async Task<SessionUser> SignInKnownAsync(ExternalIdentity known, DirectoryIdentity identity, ProviderInfo provider, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var user = await db.Users.SingleAsync(u => u.Id == known.UserId, cancellationToken);
        if (!user.CanSignIn(now))
        {
            throw await RefuseAsync(user.Id, identity, provider, ReasonUser, cancellationToken);
        }

        // An email the directory moved to another ProteoSM user would merge two people; an admin resolves it.
        var email = User.NormalizeEmail(identity.Email);
        if (user.NormalizedEmail != email && await db.Users.AnyAsync(u => u.Id != user.Id && u.NormalizedEmail == email, cancellationToken))
        {
            throw await RefuseAsync(user.Id, identity, provider, ReasonEmail, cancellationToken);
        }

        return await CompleteAsync(user, known, identity, provider, now, cancellationToken);
    }

    /// <summary>Every check runs before any change, so a refused sign-in never links or creates an account.</summary>
    private async Task<(SessionUser? Session, (Guid UserId, string Reason)? Refusal)> LinkOrCreateAsync(
        DirectoryIdentity identity, ProviderInfo provider, DomainStanding standing, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var email = User.NormalizeEmail(identity.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email, cancellationToken);
        if (user is not null)
        {
            if (!user.CanSignIn(now))
            {
                return (null, (user.Id, ReasonUser));
            }

            if (!await MayLinkAsync(user, identity, standing, now, cancellationToken))
            {
                return (null, (user.Id, ReasonLink));
            }
        }
        else
        {
            user = User.CreateFromDirectory(identity.FirstName, identity.LastName, identity.Email, now);
            db.Users.Add(user);
            audit.Record(AuditActions.UserCreatedFromDirectory, AuditEntityTypes.User, user.Id, actorUserId: user.Id,
                newValues: new { user.Email, Provider = provider.DisplayName, identity.ProviderId });
        }

        user.RegisterIdentityLink(now);
        var link = ExternalIdentity.Create(user.Id, identity.ProviderId, identity.AuthorityKey, identity.SubjectId, now);
        db.ExternalIdentities.Add(link);
        audit.Record(AuditActions.UserIdentityLinked, AuditEntityTypes.User, user.Id, actorUserId: user.Id,
            newValues: new { Provider = provider.DisplayName, identity.ProviderId });
        return (await CompleteAsync(user, link, identity, provider, now, cancellationToken), null);
    }

    /// <summary>
    /// The same email alone does not prove the same person. Without an admin's permission only the default provider of the
    /// domain (or LDAP for a domain no one has) links, and only a user without any identity who is not an admin with a
    /// local password. A second account of one directory is never linked: an admin removes the old one first.
    /// </summary>
    private async Task<bool> MayLinkAsync(User user, DirectoryIdentity identity, DomainStanding standing, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var authorities = await db.ExternalIdentities.Where(i => i.UserId == user.Id).Select(i => i.AuthorityKey).ToListAsync(cancellationToken);
        if (authorities.Contains(identity.AuthorityKey, StringComparer.Ordinal))
        {
            return false;
        }

        var adminWithPassword = user is { Role: UserRole.Admin, HasLocalPassword: true };
        return user.CanLinkIdentity(now) || (authorities.Count == 0 && standing != DomainStanding.Alternative && !adminWithPassword);
    }

    private async Task<SessionUser> CompleteAsync(
        User user, ExternalIdentity link, DirectoryIdentity identity, ProviderInfo provider, DateTimeOffset now, CancellationToken cancellationToken)
    {
        user.RefreshFromDirectory(identity.FirstName, identity.LastName, identity.Email, now);
        user.RegisterSuccessfulSignIn(now);
        user.DropUnusedTemporaryPassword(now);
        link.RegisterSignIn(now);
        audit.Record(AuditActions.DirectorySignIn, AuditEntityTypes.User, user.Id, actorUserId: user.Id,
            newValues: new { Provider = provider.DisplayName, identity.ProviderId });
        await db.SaveChangesAsync(cancellationToken);
        return SessionUser.From(user);
    }

    private async Task<AuthenticationFailedException> RefuseAsync(
        Guid? userId, DirectoryIdentity identity, ProviderInfo? provider, string reason, CancellationToken cancellationToken)
    {
        audit.Record(AuditActions.LoginFailed, AuditEntityTypes.User, userId,
            newValues: new { Provider = provider?.DisplayName, identity.ProviderId, Reason = reason });
        await db.SaveChangesAsync(cancellationToken);
        return new AuthenticationFailedException();
    }
}
