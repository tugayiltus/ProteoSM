using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProteoSM.Api.Auth;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>
/// Several OpenID Connect providers at once, each with its own scheme and callback (ADR-0063). The real handler runs the
/// whole code flow against <see cref="FakeOidcServers"/>.
/// </summary>
[Collection(ApiCollection2.Name)]
public sealed class OidcProvidersTests(ApiFactory factory) : IAsyncLifetime
{
    private const string TenantA = "6f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f";
    private const string TenantB = "7a2d3c6f-2b3c-4d5e-9f0a-1b2c3d4e5f60";
    private const string Keycloak = "https://sso.gamma.example/realms/musteri";
    private const string Okta = "https://delta.okta.example";
    private const string LegacyCallback = "/api/v1/auth/oidc/callback";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.OidcServers.ForeignIssuers.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string StartPath(AuthProvider provider) => $"/api/v1/auth/oidc/{provider.Id}/start";

    private static string CallbackPath(AuthProvider provider) => $"/api/v1/auth/oidc/{provider.Id}/callback";

    private static FakeToken EntraToken(string tenant, string email) =>
        new(new Dictionary<string, object> { ["tid"] = tenant, ["oid"] = "oid-" + email, ["sub"] = "s", ["preferred_username"] = email, ["given_name"] = "Ayşe", ["family_name"] = "Kaya" });

    private static FakeToken OidcToken(string email, bool verified = true) =>
        new(new Dictionary<string, object> { ["sub"] = "sub-" + email, ["email"] = email, ["email_verified"] = verified, ["given_name"] = "Ayşe", ["family_name"] = "Kaya" });

    private Task<AuthProvider> AddKeycloakAsync() => TestProviders.AddOidcAsync(factory, "Gamma", Keycloak, TestProviders.Default("gamma.example"));

    private Task<AuthProvider> AddOktaAsync() => TestProviders.AddOidcAsync(factory, "Delta", Okta, TestProviders.Default("delta.example"));

    private static async Task<Uri> StartAsync(ApiClient client, AuthProvider provider)
    {
        using var start = await client.GetAsync(StartPath(provider));
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.True(start.Headers.Location!.IsAbsoluteUri, $"Not sent to the provider: {start.Headers.Location}");
        return start.Headers.Location;
    }

    /// <summary>Entra answers with a posted form, the others in the query.</summary>
    private static Task<HttpResponseMessage> AnswerAsync(ApiClient client, AuthProvider provider, string path, string query) =>
        provider.Type == AuthProviderType.Entra
            ? client.Http.PostAsync(path, new FormUrlEncodedContent(QueryHelpers.ParseQuery(query).ToDictionary(p => p.Key, p => p.Value.ToString())), Ct)
            : client.GetAsync(path + query);

    private async Task<(ApiClient Client, string? Location)> SignInAsync(AuthProvider provider, FakeToken token, string? callbackPath = null)
    {
        var client = ApiClient.Create(factory);
        var redirect = await StartAsync(client, provider);
        using var answer = await AnswerAsync(client, provider, callbackPath ?? CallbackPath(provider), factory.OidcServers.Authorize(redirect, token));
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        return (client, answer.Headers.Location?.OriginalString);
    }

    private async Task AssertSignedInAsync(AuthProvider provider, FakeToken token, string email, string? callbackPath = null)
    {
        var (client, location) = await SignInAsync(provider, token, callbackPath);
        Assert.Equal("/", location);
        using var me = await client.GetAsync(ApiClient.MePath);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(email, (await client.ReadJsonAsync<JsonElement>(me)).GetProperty("email").GetString());
    }

    private async Task AssertRefusedAsync(AuthProvider provider, FakeToken token)
    {
        var (client, location) = await SignInAsync(provider, token);
        await AssertNoSessionAsync(client, location);
    }

    private static async Task AssertNoSessionAsync(ApiClient client, string? location)
    {
        Assert.Equal(OidcAuthentication.ErrorRedirect, location);
        using var me = await client.GetAsync(ApiClient.MePath);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    private async Task ChangeAsync(AuthProvider provider, Action<AuthProvider> change)
    {
        await using var db = factory.Database.CreateDbContext();
        change(await db.AuthProviders.Include(p => p.Oidc).SingleAsync(p => p.Id == provider.Id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Two_entra_tenants_and_two_other_providers_sign_people_in_side_by_side()
    {
        var alfa = await TestProviders.AddEntraAsync(factory, "Alfa", TenantA, TestProviders.Default("alfa.example"));
        var beta = await TestProviders.AddEntraAsync(factory, "Beta", TenantB, TestProviders.Default("beta.example"));
        var gamma = await AddKeycloakAsync();
        var delta = await AddOktaAsync();

        await AssertSignedInAsync(alfa, EntraToken(TenantA, "ayse@alfa.example"), "ayse@alfa.example");
        await AssertSignedInAsync(beta, EntraToken(TenantB, "ayse@beta.example"), "ayse@beta.example");
        await AssertSignedInAsync(gamma, OidcToken("ayse@gamma.example"), "ayse@gamma.example");
        await AssertSignedInAsync(delta, OidcToken("ayse@delta.example"), "ayse@delta.example");
    }

    [Fact]
    public async Task Each_provider_gets_its_own_callback_on_the_public_address()
    {
        var gamma = await AddKeycloakAsync();

        var query = QueryHelpers.ParseQuery((await StartAsync(ApiClient.Create(factory), gamma)).Query);

        Assert.Equal(ApiFactory.PublicBaseUrl + CallbackPath(gamma), query["redirect_uri"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
    }

    [Fact]
    public async Task An_answer_for_one_provider_is_refused_at_the_callback_of_another()
    {
        var gamma = await AddKeycloakAsync();
        var delta = await AddOktaAsync();

        var (client, location) = await SignInAsync(gamma, OidcToken("ayse@gamma.example"), CallbackPath(delta));

        await AssertNoSessionAsync(client, location);
    }

    [Fact]
    public async Task A_token_with_a_wrong_issuer_audience_nonce_or_signature_is_refused()
    {
        var gamma = await AddKeycloakAsync();
        var token = OidcToken("ayse@gamma.example");

        await AssertRefusedAsync(gamma, token with { Issuer = Okta });
        await AssertRefusedAsync(gamma, token with { Audience = "another-client" });
        await AssertRefusedAsync(gamma, token with { Nonce = "another-nonce" });
        await AssertRefusedAsync(gamma, token with { ForeignKey = true });
        // The token itself is fine, so each refusal above had the one named cause.
        await AssertSignedInAsync(gamma, token, "ayse@gamma.example");
    }

    [Fact]
    public async Task A_token_of_another_tenant_is_refused()
    {
        var alfa = await TestProviders.AddEntraAsync(factory, "Alfa", TenantA, TestProviders.Default("alfa.example"));

        await AssertRefusedAsync(alfa, EntraToken(TenantB, "ayse@alfa.example"));
    }

    [Fact]
    public async Task An_unverified_email_is_refused_unless_the_admin_accepts_it()
    {
        var gamma = await AddKeycloakAsync();
        var token = OidcToken("ayse@gamma.example", verified: false);

        await AssertRefusedAsync(gamma, token);
        await ChangeAsync(gamma, p => p.UpdateOidc(TestProviders.OidcValues(factory, Keycloak) with { RequireVerifiedEmail = false }, DateTimeOffset.UtcNow));

        await AssertSignedInAsync(gamma, token, "ayse@gamma.example");
    }

    [Fact]
    public async Task The_old_callback_serves_only_the_provider_taken_over()
    {
        var alfa = await TestProviders.AddEntraAsync(factory, "Alfa", TenantA, TestProviders.Default("alfa.example"));
        var beta = await TestProviders.AddEntraAsync(factory, "Beta", TenantB, TestProviders.Default("beta.example"));
        await using (var db = factory.Database.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync($"UPDATE oidc_provider_settings SET uses_legacy_callback = true WHERE provider_id = {alfa.Id}", Ct);
        }

        await AssertSignedInAsync(alfa, EntraToken(TenantA, "ayse@alfa.example"), "ayse@alfa.example", LegacyCallback);
        var (client, location) = await SignInAsync(beta, EntraToken(TenantB, "ayse@beta.example"), LegacyCallback);
        await AssertNoSessionAsync(client, location);
    }

    [Fact]
    public async Task A_provider_disabled_during_a_sign_in_ends_at_the_login_page()
    {
        var alfa = await TestProviders.AddEntraAsync(factory, "Alfa", TenantA, TestProviders.Default("alfa.example"));
        var gamma = await AddKeycloakAsync();
        foreach (var (provider, token) in new[] { (alfa, EntraToken(TenantA, "ayse@alfa.example")), (gamma, OidcToken("ayse@gamma.example")) })
        {
            var client = ApiClient.Create(factory);
            var query = factory.OidcServers.Authorize(await StartAsync(client, provider), token);
            await ChangeAsync(provider, p => p.Disable(DateTimeOffset.UtcNow));

            using var answer = await AnswerAsync(client, provider, CallbackPath(provider), query);
            using var start = await client.GetAsync(StartPath(provider));

            Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
            await AssertNoSessionAsync(client, answer.Headers.Location?.OriginalString);
            Assert.Equal(OidcAuthentication.ErrorRedirect, start.Headers.Location?.OriginalString);
        }
    }

    [Fact]
    public async Task An_unreadable_secret_stops_only_its_own_provider()
    {
        var gamma = await AddKeycloakAsync();
        var delta = await AddOktaAsync();
        await ChangeAsync(gamma, p => p.UpdateOidc(TestProviders.OidcValues(factory, Keycloak) with { ProtectedClientSecret = "not-a-cipher" }, DateTimeOffset.UtcNow));
        var client = ApiClient.Create(factory);

        using var start = await client.GetAsync(StartPath(gamma));
        using var health = await client.GetAsync("/api/v1/health");

        Assert.Equal((HttpStatusCode.Redirect, OidcAuthentication.ErrorRedirect), (start.StatusCode, start.Headers.Location?.OriginalString));
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        await AssertSignedInAsync(delta, OidcToken("ayse@delta.example"), "ayse@delta.example");
    }

    [Fact]
    public async Task Metadata_that_speaks_for_another_issuer_is_refused()
    {
        factory.OidcServers.ForeignIssuers[Keycloak] = Okta;
        var gamma = await AddKeycloakAsync();

        using var start = await ApiClient.Create(factory).GetAsync(StartPath(gamma));

        Assert.Equal((HttpStatusCode.Redirect, OidcAuthentication.ErrorRedirect), (start.StatusCode, start.Headers.Location?.OriginalString));
    }

    [Fact]
    public async Task Changed_settings_are_used_by_the_next_sign_in_without_a_restart()
    {
        var gamma = await AddKeycloakAsync();
        await StartAsync(ApiClient.Create(factory), gamma);

        await ChangeAsync(gamma, p => p.UpdateOidc(TestProviders.OidcValues(factory, Okta) with { ClientId = "new-client" }, DateTimeOffset.UtcNow));
        var redirect = await StartAsync(ApiClient.Create(factory), gamma);

        Assert.StartsWith(Okta, redirect.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("new-client", QueryHelpers.ParseQuery(redirect.Query)["client_id"].ToString());
    }

    [Fact]
    public async Task A_failed_first_read_of_the_settings_does_not_stay()
    {
        var gamma = AuthProvider.CreateOidc("Gamma", TestProviders.OidcValues(factory, Keycloak), DateTimeOffset.UtcNow);
        gamma.SetDomains([TestProviders.Default("gamma.example")], DateTimeOffset.UtcNow);
        gamma.RecordTest(ok: true, null, DateTimeOffset.UtcNow);
        gamma.Enable(DateTimeOffset.UtcNow);
        // The row is not there yet, which fails like a database that is away for a moment; ASP.NET Core keeps that failure.
        var options = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>();
        Assert.Throws<InvalidOperationException>(() => options.Get(OidcSchemes.NameFor(gamma.Id)));
        await using (var db = factory.Database.CreateDbContext())
        {
            db.AuthProviders.Add(gamma);
            await db.SaveChangesAsync(Ct);
        }

        await AssertSignedInAsync(gamma, OidcToken("ayse@gamma.example"), "ayse@gamma.example");
    }
}
