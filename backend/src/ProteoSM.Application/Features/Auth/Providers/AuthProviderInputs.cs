using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>Settings of an LDAP provider. On a change, no password means "keep the stored one".</summary>
public sealed record LdapProviderInput(
    string DisplayName,
    IReadOnlyList<LdapServerAddress> Servers,
    LdapSecurity Security,
    string BaseDn,
    string BindDn,
    string? BindPassword,
    string? UserFilter,
    string UsernameAttribute,
    string EmailAttribute,
    string FirstNameAttribute,
    string LastNameAttribute,
    string UniqueIdAttribute,
    int TimeoutSeconds)
{
    internal LdapProviderValues ToValues(string? protectedPassword) => new(
        Servers, Security, BaseDn, BindDn, protectedPassword, UserFilter,
        new LdapAttributeMap(UsernameAttribute, EmailAttribute, FirstNameAttribute, LastNameAttribute, UniqueIdAttribute), TimeoutSeconds);
}

/// <summary>Settings of a Microsoft Entra tenant. On a change, no secret means "keep the stored one".</summary>
public sealed record EntraProviderInput(string DisplayName, string TenantId, string ClientId, string? ClientSecret)
{
    internal EntraProviderValues ToValues(string? protectedSecret) => new(TenantId, ClientId, protectedSecret);
}

/// <summary>Settings of a standard OpenID Connect provider. On a change, no secret means "keep the stored one".</summary>
public sealed record OidcProviderInput(
    string DisplayName,
    string Authority,
    string? DiscoveryUrl,
    string ClientId,
    string? ClientSecret,
    IReadOnlyList<string> Scopes,
    string UsernameClaim,
    string EmailClaim,
    string FirstNameClaim,
    string LastNameClaim,
    bool RequireVerifiedEmail)
{
    internal OidcProviderValues ToValues(string? protectedSecret) => new(
        Authority, DiscoveryUrl, ClientId, protectedSecret, Scopes, new OidcClaimMap(UsernameClaim, EmailClaim, FirstNameClaim, LastNameClaim), RequireVerifiedEmail);
}

internal static partial class AuthProviderRules
{
    public const int MaxServers = 5;
    public const int MaxScopes = 20;
    public const int MinTimeoutSeconds = 1;
    public const int MaxTimeoutSeconds = 60;
    public const string OpenIdScope = "openid";
    private const int MinPort = 1;
    private const int MaxPort = 65535;

    public static bool IsServer(LdapServerAddress? server) =>
        server?.Host is { } host
        && host.Trim().Length <= LdapProviderServer.HostMaxLength
        && Uri.CheckHostName(host.Trim()) != UriHostNameType.Unknown
        && server.Port is >= MinPort and <= MaxPort;

    /// <summary>HTTPS, without a user name, query or fragment.</summary>
    public static bool IsHttpsAddress(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public static bool IsScope(string? value) => value is { Length: > 0 and <= OidcProviderSettings.ClaimMaxLength } && !value.Any(char.IsWhiteSpace);

    public static void ValidName<T>(this IRuleBuilder<T, string> rule) => rule.NotEmpty().MaximumLength(AuthProvider.NameMaxLength);

    /// <summary>The name goes into an LDAP filter, so only the characters of an attribute name are allowed.</summary>
    public static void ValidAttribute<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(LdapProviderSettings.AttributeMaxLength).Must(a => a is null || AttributePattern().IsMatch(a.Trim()));

    public static void ValidClaim<T>(this IRuleBuilder<T, string> rule) => rule.NotEmpty().MaximumLength(OidcProviderSettings.ClaimMaxLength);

    /// <summary>The same answer as a validator, for a rule that needs the stored row.</summary>
    public static ValidationException Invalid(string field, string code) => new([new ValidationFailure(field, code) { ErrorCode = code }]);

    public static ValidationException SecretRequired(string field) => Invalid(field, ErrorCodes.Required);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex AttributePattern();
}

internal sealed class LdapProviderInputValidator : AbstractValidator<LdapProviderInput>
{
    public LdapProviderInputValidator()
    {
        RuleFor(c => c.DisplayName).ValidName();
        RuleFor(c => c.Servers).NotEmpty().Must(s => s is null || (s.Count <= AuthProviderRules.MaxServers && s.All(AuthProviderRules.IsServer)));
        RuleFor(c => c.Security).IsInEnum();
        RuleFor(c => c.BaseDn).NotEmpty().MaximumLength(LdapProviderSettings.TextMaxLength);
        RuleFor(c => c.BindDn).NotEmpty().MaximumLength(LdapProviderSettings.TextMaxLength);
        RuleFor(c => c.BindPassword).MaximumLength(LdapProviderSettings.TextMaxLength);
        RuleFor(c => c.UserFilter).MaximumLength(LdapProviderSettings.TextMaxLength);
        RuleFor(c => c.UsernameAttribute).ValidAttribute();
        RuleFor(c => c.EmailAttribute).ValidAttribute();
        RuleFor(c => c.FirstNameAttribute).ValidAttribute();
        RuleFor(c => c.LastNameAttribute).ValidAttribute();
        RuleFor(c => c.UniqueIdAttribute).ValidAttribute();
        RuleFor(c => c.TimeoutSeconds).InclusiveBetween(AuthProviderRules.MinTimeoutSeconds, AuthProviderRules.MaxTimeoutSeconds);
    }
}

internal sealed class EntraProviderInputValidator : AbstractValidator<EntraProviderInput>
{
    public EntraProviderInputValidator()
    {
        RuleFor(c => c.DisplayName).ValidName();
        RuleFor(c => c.TenantId).Must(t => Guid.TryParse(t, out _));
        RuleFor(c => c.ClientId).NotEmpty().MaximumLength(OidcProviderSettings.TextMaxLength);
        RuleFor(c => c.ClientSecret).MaximumLength(OidcProviderSettings.TextMaxLength);
    }
}

internal sealed class OidcProviderInputValidator : AbstractValidator<OidcProviderInput>
{
    public OidcProviderInputValidator()
    {
        RuleFor(c => c.DisplayName).ValidName();
        RuleFor(c => c.Authority).MaximumLength(OidcProviderSettings.TextMaxLength).Must(AuthProviderRules.IsHttpsAddress);
        RuleFor(c => c.DiscoveryUrl).MaximumLength(OidcProviderSettings.TextMaxLength).Must(AuthProviderRules.IsHttpsAddress)
            .When(c => !string.IsNullOrWhiteSpace(c.DiscoveryUrl));
        RuleFor(c => c.ClientId).NotEmpty().MaximumLength(OidcProviderSettings.TextMaxLength);
        RuleFor(c => c.ClientSecret).MaximumLength(OidcProviderSettings.TextMaxLength);
        RuleFor(c => c.Scopes).NotEmpty().Must(s => s is null
            || (s.Count <= AuthProviderRules.MaxScopes && s.All(AuthProviderRules.IsScope) && s.Contains(AuthProviderRules.OpenIdScope, StringComparer.Ordinal)));
        RuleFor(c => c.UsernameClaim).ValidClaim();
        RuleFor(c => c.EmailClaim).ValidClaim();
        RuleFor(c => c.EmailClaim).Must(OidcIdentityMapper.CanBeVerified).WithErrorCode(ErrorCodes.AuthProviderEmailClaimUnverifiable)
            .When(c => c.RequireVerifiedEmail && !string.IsNullOrWhiteSpace(c.EmailClaim));
        RuleFor(c => c.FirstNameClaim).ValidClaim();
        RuleFor(c => c.LastNameClaim).ValidClaim();
    }
}
