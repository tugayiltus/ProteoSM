using System.Diagnostics.CodeAnalysis;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>Names and paths of the OpenID Connect providers: each one has its own scheme and its own callback (ADR-0063).</summary>
public static class OidcSchemes
{
    /// <summary>The only callback before ADR-0063; the Entra registration of the provider taken over still names it.</summary>
    public const string LegacyCallbackPath = PathPrefix + "callback";
    private const string PathPrefix = "/api/v1/auth/oidc/";
    private const string CallbackSuffix = "/callback";
    private const string NamePrefix = "oidc-";

    public static string NameFor(Guid providerId) => NamePrefix + providerId.ToString();

    public static bool TryParseName([NotNullWhen(true)] string? scheme, out Guid providerId)
    {
        providerId = Guid.Empty;
        return scheme is not null && scheme.StartsWith(NamePrefix, StringComparison.Ordinal) && Guid.TryParseExact(scheme[NamePrefix.Length..], "D", out providerId);
    }

    public static string CallbackPathFor(OidcProviderSettings settings) =>
        settings.UsesLegacyCallback ? LegacyCallbackPath : PathPrefix + settings.ProviderId.ToString() + CallbackSuffix;

    /// <summary>True for every callback path; the provider id is null on the legacy one.</summary>
    public static bool IsCallbackPath(string? path, out Guid? providerId)
    {
        providerId = null;
        if (string.Equals(path, LegacyCallbackPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (path is null
            || path.Length <= PathPrefix.Length + CallbackSuffix.Length
            || !path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase)
            || !path.EndsWith(CallbackSuffix, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(path[PathPrefix.Length..^CallbackSuffix.Length], "D", out var id))
        {
            return false;
        }

        providerId = id;
        return true;
    }
}
