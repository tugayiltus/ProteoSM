using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Infrastructure.Net;

namespace ProteoSM.Infrastructure.Identity;

/// <summary>
/// Reads the metadata and the signing keys of a provider, then redeems a code that does not exist (ADR-0063): a server
/// checks the client before the code, so <c>invalid_grant</c> proves the client id and secret, <c>invalid_client</c>
/// refuses them. Any other answer leaves the secret unconfirmed. A Microsoft Entra tenant has its own, exact test.
/// </summary>
public sealed class OidcConnectionTester(OidcBackchannel backchannel, IEntraConnectionTester entra, IOptions<AppOptions> app) : IOidcConnectionTester
{
    private const string TokenEndpointField = "token_endpoint";
    private const string AuthorizationEndpointField = "authorization_endpoint";
    private const string UnknownCode = "proteosm-connection-test";
    /// <summary>RFC 7636 asks for at least 43 characters.</summary>
    private const string CodeVerifier = "proteosm-connection-test-proteosm-connection-test";
    private const string InvalidGrant = "invalid_grant";
    private static readonly string[] ClientRefused = ["invalid_client", "unauthorized_client"];

    public async Task<OidcTestResult> TestAsync(OidcProviderSettings settings, string clientSecret, CancellationToken cancellationToken)
    {
        if (settings.TenantId is { } tenant)
        {
            var (ok, errorCode) = await entra.TestAsync(tenant, settings.ClientId, clientSecret, cancellationToken);
            return new OidcTestResult(ok, errorCode, SecretConfirmed: ok);
        }

        try
        {
            return await TestGenericAsync(settings, clientSecret, cancellationToken);
        }
        catch (Exception e) when (IsTargetRefused(e))
        {
            return Failed(ErrorCodes.AuthOidcAddressRefused);
        }
        catch (JsonException)
        {
            return Failed(ErrorCodes.AuthOidcDiscoveryFailed);
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return Failed(ErrorCodes.AuthDirectoryUnavailable);
        }
    }

    private async Task<OidcTestResult> TestGenericAsync(OidcProviderSettings settings, string clientSecret, CancellationToken cancellationToken)
    {
        if (await ReadObjectAsync(OidcDiscovery.MetadataAddressOf(settings), cancellationToken) is not { } metadata
            || Text(metadata, TokenEndpointField) is not { } tokenEndpoint
            || !OidcDiscovery.IsHttps(Text(metadata, AuthorizationEndpointField))
            || Text(metadata, "jwks_uri") is not { } keysAddress)
        {
            return Failed(ErrorCodes.AuthOidcDiscoveryFailed);
        }

        if (!OidcDiscovery.IssuerMatches(settings, Text(metadata, "issuer")))
        {
            return Failed(ErrorCodes.AuthOidcIssuerMismatch);
        }

        if (await ReadObjectAsync(keysAddress, cancellationToken) is not { } keySet
            || !keySet.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() == 0)
        {
            return Failed(ErrorCodes.AuthOidcDiscoveryFailed);
        }

        return await TestClientAsync(settings, tokenEndpoint, clientSecret, cancellationToken);
    }

    /// <summary>Sends the secret in the body, as the sign-in does, so a client set up for another method fails here too.</summary>
    private async Task<OidcTestResult> TestClientAsync(OidcProviderSettings settings, string tokenEndpoint, string clientSecret, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(tokenEndpoint, UriKind.Absolute, out var endpoint))
        {
            return Failed(ErrorCodes.AuthOidcDiscoveryFailed);
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = UnknownCode,
            ["redirect_uri"] = app.Value.PublicBaseUrl.TrimEnd('/') + OidcSchemes.CallbackPathFor(settings),
            ["client_id"] = settings.ClientId,
            ["client_secret"] = clientSecret,
            ["code_verifier"] = CodeVerifier,
        });
        using var response = await backchannel.Generic.PostAsync(endpoint, form, cancellationToken);
        var error = await ReadErrorAsync(response, cancellationToken);
        return ClientRefused.Contains(error)
            ? Failed(ErrorCodes.AuthOidcClientInvalid)
            : new OidcTestResult(Ok: true, ErrorCode: null, SecretConfirmed: error == InvalidGrant);
    }

    private async Task<JsonElement?> ReadObjectAsync(string address, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            return null;
        }

        using var response = await backchannel.Generic.GetAsync(uri, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var document = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return document.ValueKind == JsonValueKind.Object ? document : null;
    }

    /// <summary>The token endpoint is only asked for its error name; an answer that is no JSON confirms nothing.</summary>
    private static async Task<string?> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            return body.ValueKind == JsonValueKind.Object ? Text(body, "error") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTargetRefused(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is OutboundTargetRefusedException)
            {
                return true;
            }
        }

        return false;
    }

    private static OidcTestResult Failed(string errorCode) => new(Ok: false, errorCode, SecretConfirmed: false);
}
