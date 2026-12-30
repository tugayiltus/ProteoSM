using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>What a fake server puts into the token of one sign-in; null keeps the correct value.</summary>
public sealed record FakeToken(IReadOnlyDictionary<string, object> Claims)
{
    public string? Issuer { get; init; }

    public string? Audience { get; init; }

    public string? Nonce { get; init; }

    public bool ForeignKey { get; init; }
}

/// <summary>
/// Plays every OpenID Connect server without a network: any address ending in the metadata path is an issuer of its own.
/// The real handler reads the metadata and keys, redeems the code with PKCE and validates a signed token.
/// </summary>
public sealed class FakeOidcServers : HttpMessageHandler
{
    public const string Secret = "secret";
    private const string MetadataSuffix = "/.well-known/openid-configuration";
    private const string KeysSuffix = "/keys";
    private const string TokenSuffix = "/token";
    private const string KeyId = "fake-key";

    private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = KeyId };
    private readonly RsaSecurityKey _foreignKey = new(RSA.Create(2048)) { KeyId = KeyId };
    private readonly ConcurrentDictionary<string, (Dictionary<string, string> Request, FakeToken Token)> _codes = new();

    /// <summary>Servers whose metadata names another issuer than their own address.</summary>
    public ConcurrentDictionary<string, string> ForeignIssuers { get; } = new();

    /// <summary>The user signs in at the provider: turns the redirect of the API into the query of the callback.</summary>
    public string Authorize(Uri redirect, FakeToken token)
    {
        var request = QueryHelpers.ParseQuery(redirect.Query).ToDictionary(p => p.Key, p => p.Value.ToString());
        var code = Guid.NewGuid().ToString("N");
        _codes[code] = (request, token);
        return QueryHelpers.AddQueryString(string.Empty, new Dictionary<string, string?> { ["code"] = code, ["state"] = request["state"] });
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = request.RequestUri!.GetLeftPart(UriPartial.Path);
        if (address.EndsWith(MetadataSuffix, StringComparison.Ordinal))
        {
            var issuer = address[..^MetadataSuffix.Length];
            return Json(new Dictionary<string, object>
            {
                ["issuer"] = ForeignIssuers.GetValueOrDefault(issuer, issuer),
                ["authorization_endpoint"] = issuer + "/authorize",
                ["token_endpoint"] = issuer + TokenSuffix,
                ["jwks_uri"] = issuer + KeysSuffix,
            });
        }

        if (address.EndsWith(KeysSuffix, StringComparison.Ordinal))
        {
            var key = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(_key.Rsa.ExportParameters(false)) { KeyId = KeyId });
            return Json(new { keys = new[] { new { kty = key.Kty, kid = key.Kid, use = "sig", n = key.N, e = key.E } } });
        }

        return address.EndsWith(TokenSuffix, StringComparison.Ordinal)
            ? Redeem(address[..^TokenSuffix.Length], QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken)).ToDictionary(p => p.Key, p => p.Value.ToString()))
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Redeem(string issuer, Dictionary<string, string> form)
    {
        if (form.GetValueOrDefault("client_secret") != Secret)
        {
            return Json(new { error = "invalid_client" }, HttpStatusCode.Unauthorized);
        }

        if (!_codes.TryRemove(form["code"], out var sign)
            || sign.Request["client_id"] != form["client_id"]
            || sign.Request["redirect_uri"] != form["redirect_uri"]
            || sign.Request["code_challenge"] != Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]))))
        {
            return Json(new { error = "invalid_grant" }, HttpStatusCode.BadRequest);
        }

        var claims = new Dictionary<string, object>(sign.Token.Claims) { ["nonce"] = sign.Token.Nonce ?? sign.Request["nonce"] };
        var idToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = sign.Token.Issuer ?? issuer,
            Audience = sign.Token.Audience ?? form["client_id"],
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(sign.Token.ForeignKey ? _foreignKey : _key, SecurityAlgorithms.RsaSha256),
        });
        return Json(new { access_token = "access", token_type = "Bearer", expires_in = 300, id_token = idToken });
    }

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = JsonContent.Create(body) };
}
