namespace ProteoSM.Domain.Auth;

/// <summary>How a login provider checks a user (ADR-0063).</summary>
public enum AuthProviderType
{
    Local,
    Ldap,
    Entra,
    Oidc,
}
