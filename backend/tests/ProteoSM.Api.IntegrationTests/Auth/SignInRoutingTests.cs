using System.Net;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;
using static ProteoSM.Api.IntegrationTests.Auth.TestProviders;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Which provider the login page offers for a typed name, decided from the email domain alone (ADR-0063).</summary>
[Collection(ApiCollection4.Name)]
public sealed class SignInRoutingTests(ApiFactory factory) : IAsyncLifetime
{
    private const string RoutePath = "/api/v1/auth/route";
    private const string ProvidersPath = "/api/v1/auth/providers";
    private const string LdapLoginPath = "/api/v1/auth/login/ldap";
    private const string Password = "AdŞifresi-2026";
    private const string ProviderKind = "provider";
    private const string ChoiceKind = "choice";
    private const string NoneKind = "none";

    private sealed record Offered(Guid Id, string Type, string DisplayName);

    private sealed record Route(string Kind, List<Offered> Providers)
    {
        public (string Kind, string Names) Summary => (Kind, string.Join(',', Providers.Select(p => p.DisplayName)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.LdapDirectory.Reset();
    }

    public ValueTask DisposeAsync()
    {
        factory.LdapDirectory.Reset();
        return ValueTask.CompletedTask;
    }

    private async Task<Route> RouteAsync(string identifier)
    {
        var client = ApiClient.Create(factory);
        using var response = await client.PostAsync(RoutePath, new { identifier });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await client.ReadJsonAsync<Route>(response);
    }

    [Fact]
    public async Task A_domain_goes_to_its_default_provider()
    {
        await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        var beta = await AddEntraAsync(factory, "Beta", TenantId, Default("beta.com"));

        var route = await RouteAsync("Biri@BETA.com");

        Assert.Equal((ProviderKind, "Beta"), route.Summary);
        Assert.Equal(new Offered(beta.Id, "entra", "Beta"), route.Providers[0]);
    }

    [Fact]
    public async Task Alternatives_follow_the_default_and_local_is_never_one()
    {
        await AddLdapAsync(factory, "Yedek", Alternative("alfa.com"));
        await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        await AddLdapAsync(factory, "Beta", Default("beta.com"));

        Assert.Equal((ProviderKind, "Alfa,Yedek"), (await RouteAsync("biri@alfa.com")).Summary);
    }

    [Fact]
    public async Task A_disabled_default_leaves_only_the_choice_even_of_one_alternative()
    {
        var main = await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        await AddLdapAsync(factory, "Yedek", Alternative("alfa.com"));
        await SetEnabledAsync(factory, main.Id, enabled: false);

        Assert.Equal((ChoiceKind, "Yedek"), (await RouteAsync("biri@alfa.com")).Summary);
    }

    [Fact]
    public async Task A_domain_without_an_enabled_provider_is_local_while_local_is_on_and_nothing_otherwise()
    {
        var main = await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        await AddLdapAsync(factory, "Beta", Default("beta.com"));
        await SetEnabledAsync(factory, main.Id, enabled: false);

        var open = await RouteAsync("biri@alfa.com");
        await SetEnabledAsync(factory, AuthProvider.LocalId, enabled: false);
        var closed = await RouteAsync("biri@alfa.com");

        Assert.Equal((ProviderKind, AuthProvider.LocalId), (open.Kind, Assert.Single(open.Providers).Id));
        Assert.Equal((NoneKind, 0), (closed.Kind, closed.Providers.Count));
    }

    [Fact]
    public async Task A_known_and_an_unknown_user_get_the_same_answer()
    {
        await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        await TestUsers.CreateAsync(factory, UserRole.Admin, "bilinen@alfa.com");
        await TestUsers.CreateAsync(factory, UserRole.Admin, "bilinen@baska.com");

        Assert.Equal((await RouteAsync("bilinen@alfa.com")).Summary, (await RouteAsync("bilinmeyen@alfa.com")).Summary);
        Assert.Equal((await RouteAsync("bilinen@baska.com")).Summary, (await RouteAsync("bilinmeyen@baska.com")).Summary);
    }

    [Theory]
    [InlineData("ahmet.yilmaz")]
    [InlineData("biri@eslenmemis.com")]
    public async Task Without_a_mapped_domain_the_user_chooses_and_one_provider_is_used_directly(string identifier)
    {
        await AddLdapAsync(factory, "Alfa", Default("alfa.com"));

        var several = await RouteAsync(identifier);
        await SetEnabledAsync(factory, AuthProvider.LocalId, enabled: false);
        var one = await RouteAsync(identifier);

        Assert.Equal((ChoiceKind, 2), (several.Kind, several.Providers.Count));
        Assert.Equal((ProviderKind, "Alfa"), one.Summary);
    }

    [Fact]
    public async Task The_login_page_lists_the_enabled_providers_in_their_order_with_nothing_else()
    {
        await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        var off = await AddLdapAsync(factory, "Kapalı");
        await SetEnabledAsync(factory, off.Id, enabled: false);

        using var response = await ApiClient.Create(factory).GetAsync(ProvidersPath);
        using var json = await System.Text.Json.JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(Ct), cancellationToken: Ct);

        Assert.Equal(["local", "ldap"], json.RootElement.EnumerateArray().Select(p => p.GetProperty("type").GetString()).Order(StringComparer.Ordinal).Reverse());
        Assert.All(json.RootElement.EnumerateArray(), p => Assert.Equal(["displayName", "id", "type"], p.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task An_empty_name_is_a_bad_request(string? identifier)
    {
        using var response = await ApiClient.Create(factory).PostAsync(RoutePath, new { identifier });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_password_goes_to_the_chosen_directory_and_nowhere_else_after_a_failure()
    {
        var chosen = await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        var other = await AddLdapAsync(factory, "Yedek", Alternative("alfa.com"));
        factory.LdapDirectory.Add("ayse", "ayse@alfa.com", Password, providerId: other.Id);
        // The same password also opens the local account, which must not be tried either.
        await TestUsers.CreateAsync(factory, UserRole.Admin, "ayse@alfa.com");

        using var wrong = await ApiClient.Create(factory).PostAsync(LdapLoginPath, new { providerId = chosen.Id, identifier = "ayse@alfa.com", password = TestUsers.DefaultPassword });
        factory.LdapDirectory.IsDown = true;
        using var down = await ApiClient.Create(factory).PostAsync(LdapLoginPath, new { providerId = chosen.Id, identifier = "ayse@alfa.com", password = Password });

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.ServiceUnavailable), (wrong.StatusCode, down.StatusCode));
        Assert.Equal([chosen.Id], factory.LdapDirectory.CalledProviders.Distinct());
    }

    [Fact]
    public async Task An_open_session_goes_on_after_its_provider_is_disabled_and_ends_when_the_user_is_deactivated()
    {
        var provider = await AddLdapAsync(factory, "Alfa", Default("alfa.com"));
        factory.LdapDirectory.Add("ayse", "ayse@alfa.com", Password);
        var client = ApiClient.Create(factory);
        var credentials = new { providerId = provider.Id, identifier = "ayse", password = Password };
        using (var login = await client.PostAsync(LdapLoginPath, credentials))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        await SetEnabledAsync(factory, provider.Id, enabled: false);
        using var open = await client.GetAsync(ApiClient.MePath);
        using var newSignIn = await ApiClient.Create(factory).PostAsync(LdapLoginPath, credentials);
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.NormalizedEmail == "ayse@alfa.com", Ct)).Deactivate(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        using var ended = await client.GetAsync(ApiClient.MePath);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (open.StatusCode, newSignIn.StatusCode, ended.StatusCode));
    }

    [Fact]
    public async Task The_single_method_endpoints_are_gone()
    {
        var (admin, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "yonetici@test.local");
        foreach (var path in (string[])["/api/v1/auth/method", "/api/v1/auth/oidc/start", "/api/v1/admin/auth-settings"])
        {
            using var response = await admin.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }
}
