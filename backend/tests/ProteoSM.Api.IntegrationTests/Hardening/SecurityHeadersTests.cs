using Microsoft.AspNetCore.Hosting;
using ProteoSM.Api.Http;
using ProteoSM.Api.IntegrationTests.Infrastructure;

namespace ProteoSM.Api.IntegrationTests.Hardening;

/// <summary>Every response carries the browser security headers (ADR-0060): entry pages, API results and API errors.</summary>
[Collection(ApiCollection3.Name)]
public sealed class SecurityHeadersTests(ApiFactory factory) : IDisposable
{
    private readonly string _webRoot = Directory.CreateTempSubdirectory("proteosm-web-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    [Theory]
    [InlineData("/")]
    [InlineData("/admin/users")]
    [InlineData("/api/v1/health")]
    [InlineData("/api/v1/no-such-route")]
    [InlineData("/api/v1/admin/users")]
    public async Task A_response_carries_the_security_headers(string path)
    {
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "index.html"), "user entry", Ct);
        Directory.CreateDirectory(Path.Combine(_webRoot, "admin"));
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "admin", "index.html"), "admin entry", Ct);
        using var client = factory.WithWebHostBuilder(b => b.UseWebRoot(_webRoot)).CreateDefaultClient(new Uri("https://localhost"));

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, Single(response, "Content-Security-Policy"));
        Assert.Equal(SecurityHeadersMiddleware.NoSniff, Single(response, "X-Content-Type-Options"));
        Assert.Equal(SecurityHeadersMiddleware.FrameOptions, Single(response, "X-Frame-Options"));
        Assert.Equal(SecurityHeadersMiddleware.ReferrerPolicy, Single(response, "Referrer-Policy"));
    }

    private static string Single(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.TryGetValues(name, out var values) ? values : response.Content.Headers.GetValues(name));
}
