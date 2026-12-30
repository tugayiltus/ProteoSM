using System.Net;
using ProteoSM.Api.IntegrationTests.Infrastructure;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>"Microsoft ile giriş yap" starts the OpenID Connect flow of an enabled provider (ADR-0063).</summary>
[Collection(ApiCollection2.Name)]
public sealed class EntraStartTests(ApiFactory factory) : IAsyncLifetime
{
    private static string StartPath(Guid providerId) => $"/api/v1/auth/oidc/{providerId}/start";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_start_redirects_to_microsoft_with_the_client_and_the_callback()
    {
        var provider = await TestProviders.AddEntraAsync(factory);

        using var response = await ApiClient.Create(factory).GetAsync(StartPath(provider.Id));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = Uri.UnescapeDataString(response.Headers.Location!.ToString());
        Assert.StartsWith($"https://login.microsoftonline.com/{TestProviders.TenantId}/", location, StringComparison.Ordinal);
        Assert.Contains("client_id=istemci-1", location, StringComparison.Ordinal);
        Assert.Contains($"redirect_uri={ApiFactory.PublicBaseUrl}/api/v1/auth/oidc/{provider.Id}/callback", location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_start_of_a_disabled_provider_leads_back_to_the_login_page()
    {
        var provider = await TestProviders.AddEntraAsync(factory);
        await TestProviders.SetEnabledAsync(factory, provider.Id, enabled: false);

        using var response = await ApiClient.Create(factory).GetAsync(StartPath(provider.Id));

        Assert.Equal("/login?error=sso", response.Headers.Location!.ToString());
    }
}
