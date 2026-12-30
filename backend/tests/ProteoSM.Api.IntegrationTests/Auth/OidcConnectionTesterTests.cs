using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Infrastructure.Identity;
using ProteoSM.Infrastructure.Net;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>The connection test of an OpenID Connect provider and the addresses its HTTP client may reach (ADR-0063).</summary>
public sealed class OidcConnectionTesterTests
{
    private const string Authority = "https://sso.gamma.example/realms/musteri";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OidcProviderSettings Settings(string authority = Authority) =>
        AuthProvider.CreateOidc(
            "Gamma", new OidcProviderValues(authority, null, "proteosm", "cipher", OidcProviderSettings.DefaultScopes, OidcClaimMap.Standard, true), DateTimeOffset.UnixEpoch).Oidc!;

    private static async Task<OidcTestResult> TestAsync(OidcBackchannel backchannel, OidcProviderSettings settings, string secret = FakeOidcServers.Secret)
    {
        using (backchannel)
        {
            var app = Options.Create(new AppOptions { PublicBaseUrl = ApiFactory.PublicBaseUrl });
            return await new OidcConnectionTester(backchannel, new EntraConnectionTester(backchannel.Entra), app).TestAsync(settings, secret, Ct);
        }
    }

    private static Task<OidcTestResult> TestAsync(HttpMessageHandler server, string secret = FakeOidcServers.Secret) =>
        TestAsync(new OidcBackchannel(server, server), Settings(), secret);

    [Fact]
    public async Task A_refused_code_proves_the_client_and_its_secret() =>
        Assert.Equal(new OidcTestResult(true, null, true), await TestAsync(new FakeOidcServers()));

    [Fact]
    public async Task A_wrong_secret_fails_the_test() =>
        Assert.Equal(new OidcTestResult(false, ErrorCodes.AuthOidcClientInvalid, false), await TestAsync(new FakeOidcServers(), "wrong"));

    [Fact]
    public async Task Another_answer_of_the_token_address_passes_without_proof_of_the_secret() =>
        Assert.Equal(new OidcTestResult(true, null, false), await TestAsync(new Changed("/token", HttpStatusCode.BadRequest, new { error = "invalid_request" })));

    [Fact]
    public async Task Metadata_of_another_issuer_fails_the_test()
    {
        var server = new FakeOidcServers();
        server.ForeignIssuers[Authority] = "https://evil.example";

        Assert.Equal(new OidcTestResult(false, ErrorCodes.AuthOidcIssuerMismatch, false), await TestAsync(server));
    }

    [Theory]
    [InlineData("/keys", HttpStatusCode.OK)]
    [InlineData("/openid-configuration", HttpStatusCode.OK)]
    [InlineData("/openid-configuration", HttpStatusCode.Redirect)]
    [InlineData("/openid-configuration", HttpStatusCode.NotFound)]
    public async Task Missing_metadata_or_signing_keys_fail_the_test(string path, HttpStatusCode status) =>
        Assert.Equal(new OidcTestResult(false, ErrorCodes.AuthOidcDiscoveryFailed, false), await TestAsync(new Changed(path, status, new { keys = Array.Empty<string>() })));

    [Theory]
    [InlineData("https://169.254.169.254")]
    [InlineData("https://[fe80::1]")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://[::ffff:127.0.0.1]")]
    [InlineData("https://localhost")]
    public async Task Metadata_link_local_and_loopback_addresses_are_never_contacted(string authority) =>
        Assert.Equal(new OidcTestResult(false, ErrorCodes.AuthOidcAddressRefused, false), await TestAsync(OidcBackchannel.Create(allowLoopback: false), Settings(authority)));

    [Fact]
    public async Task A_server_is_never_contacted_without_https()
    {
        using var backchannel = OidcBackchannel.Create(allowLoopback: true);

        var refusal = await Assert.ThrowsAsync<HttpRequestException>(() => backchannel.Generic.GetAsync(new Uri("http://127.0.0.1:1/"), Ct));

        Assert.Contains("HTTPS only", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_is_not_followed()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync(Ct);
            var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(Ct)))
            {
                // Skips the request headers.
            }

            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{port}/next\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), Ct);
        }, Ct);
        using var http = new HttpClient(OidcBackchannel.CreateCheckedHandler(OutboundTargetPolicy.IsAllowed));

        using var response = await http.GetAsync(new Uri($"http://127.0.0.1:{port}/"), Ct);
        await server;

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    /// <summary>A working server with one changed answer.</summary>
    private sealed class Changed(string path, HttpStatusCode status, object body) : DelegatingHandler(new FakeOidcServers())
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri!.AbsolutePath.EndsWith(path, StringComparison.Ordinal)
                ? Task.FromResult(new HttpResponseMessage(status) { Content = JsonContent.Create(body) })
                : base.SendAsync(request, cancellationToken);
    }
}
