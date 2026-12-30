namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>
/// A person a login provider has verified (OpenID Connect token or LDAP bind). <see cref="AuthorityKey"/> (see
/// <see cref="Domain.Auth.AuthorityKeys"/>) and <see cref="SubjectId"/> identify the account; the email never does (ADR-0063).
/// </summary>
public sealed record DirectoryIdentity(Guid ProviderId, string AuthorityKey, string SubjectId, string Email, string FirstName, string LastName);
