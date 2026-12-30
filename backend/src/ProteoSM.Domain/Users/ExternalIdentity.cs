namespace ProteoSM.Domain.Users;

/// <summary>
/// An account outside ProteoSM that signs in as a user (ADR-0063). <see cref="AuthorityKey"/> and <see cref="SubjectId"/>
/// identify it; the email never does.
/// </summary>
public sealed class ExternalIdentity
{
    public const int SubjectMaxLength = 512;

    private ExternalIdentity()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid UserId { get; private init; }
    public Guid ProviderId { get; private init; }
    public string AuthorityKey { get; private init; } = string.Empty;
    public string SubjectId { get; private init; } = string.Empty;
    public DateTimeOffset LinkedAt { get; private init; }
    public DateTimeOffset? LastSignInAt { get; private set; }

    public static ExternalIdentity Create(Guid userId, Guid providerId, string authorityKey, string subjectId, DateTimeOffset now) =>
        new() { UserId = userId, ProviderId = providerId, AuthorityKey = authorityKey, SubjectId = subjectId, LinkedAt = now };

    public void RegisterSignIn(DateTimeOffset now) => LastSignInAt = now;
}
