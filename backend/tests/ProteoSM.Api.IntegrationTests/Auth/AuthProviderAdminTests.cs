using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;
using static ProteoSM.Api.IntegrationTests.Auth.TestProviders;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Administration of the login providers (ADR-0063).</summary>
[Collection(ApiCollection4.Name)]
public sealed class AuthProviderAdminTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Providers = "/api/v1/admin/auth-providers";
    private const string UsersPath = "/api/v1/admin/users";
    private const string Keycloak = "https://sso.gamma.example/realms/musteri";
    private const string BindPassword = "cok-gizli-parola";
    private const string TenantA = "6f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f";

    private ApiClient _admin = null!;
    private User _adminUser = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.OidcServers.ForeignIssuers.Clear();
        factory.LdapDirectory.Reset();
        (_admin, _adminUser) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "yonetici@test.local");
    }

    public ValueTask DisposeAsync()
    {
        factory.LdapDirectory.Reset();
        return ValueTask.CompletedTask;
    }

    private static Dictionary<string, object?> LdapInput(string name = "Merkez", string host = "dc1.sirket.local", string? bindPassword = BindPassword) => new()
    {
        ["displayName"] = name,
        ["servers"] = new[] { new { host, port = 636 } },
        ["security"] = "ldaps",
        ["baseDn"] = "DC=sirket,DC=local",
        ["bindDn"] = "CN=svc",
        ["bindPassword"] = bindPassword,
        ["userFilter"] = null,
        ["usernameAttribute"] = "sAMAccountName",
        ["emailAttribute"] = "mail",
        ["firstNameAttribute"] = "givenName",
        ["lastNameAttribute"] = "sn",
        ["uniqueIdAttribute"] = "objectGUID",
        ["timeoutSeconds"] = 10,
    };

    private static Dictionary<string, object?> OidcInput(string name = "Gamma", string authority = Keycloak, string? clientSecret = FakeOidcServers.Secret, string clientId = "proteosm") => new()
    {
        ["displayName"] = name,
        ["authority"] = authority,
        ["discoveryUrl"] = null,
        ["clientId"] = clientId,
        ["clientSecret"] = clientSecret,
        ["scopes"] = new[] { "openid", "profile", "email" },
        ["usernameClaim"] = "preferred_username",
        ["emailClaim"] = "email",
        ["firstNameClaim"] = "given_name",
        ["lastNameClaim"] = "family_name",
        ["requireVerifiedEmail"] = true,
    };

    private static string At(Guid id, string action = "") => action.Length == 0 ? $"{Providers}/{id}" : $"{Providers}/{id}/{action}";

    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal((status, code), (response.StatusCode, await ApiClient.ReadCodeAsync(response)));
        response.Dispose();
    }

    private async Task<Provider> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        var provider = await _admin.ReadJsonAsync<Provider>(response);
        response.Dispose();
        return provider;
    }

    private async Task<Provider> GetProviderAsync(Guid id) => await OkAsync(await _admin.GetAsync(At(id)));

    private async Task<Provider> CreateLdapAsync(string name = "Merkez") =>
        await OkAsync(await _admin.PostAsync(Providers + "/ldap", LdapInput(name)), HttpStatusCode.Created);

    private async Task<Provider> CreateEnabledOidcAsync()
    {
        var created = await OkAsync(await _admin.PostAsync(Providers + "/oidc", OidcInput()), HttpStatusCode.Created);
        using var test = await _admin.PostAsync(At(created.Id, "test"));
        Assert.True((await _admin.ReadJsonAsync<JsonElement>(test)).GetProperty("ok").GetBoolean());
        return await OkAsync(await _admin.PostAsync(At(created.Id, "enable"), new { version = (await GetProviderAsync(created.Id)).Version }));
    }

    private Task<HttpResponseMessage> SetDomainsAsync(Provider provider, bool confirm, bool moveDefault, params ProviderDomainValue[] domains) =>
        _admin.PutAsync(At(provider.Id, "domains"), new { version = provider.Version, domains, alternativesConfirmed = confirm, moveDefaults = moveDefault });

    private async Task RemoveLocalPasswordsAsync()
    {
        await using var db = factory.Database.CreateDbContext();
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, string.Empty), Ct);
    }

    private async Task<List<AuditEvent>> AuditAsync(string action)
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.AuditEvents.AsNoTracking().Where(e => e.Action == action).ToListAsync(Ct);
    }

    private async Task LinkAsync(Guid userId, Guid providerId)
    {
        await using var db = factory.Database.CreateDbContext();
        db.ExternalIdentities.Add(ExternalIdentity.Create(userId, providerId, $"ldap:{providerId}", Guid.NewGuid().ToString(), DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_new_provider_is_stored_disabled_after_the_built_in_one()
    {
        var created = await CreateLdapAsync();

        Assert.False(created.IsEnabled);
        Assert.False(created.IsTested);
        using var list = await _admin.GetAsync(Providers);
        var all = await _admin.ReadJsonAsync<List<Provider>>(list);
        Assert.Equal([AuthProvider.LocalId, created.Id], all.Select(p => p.Id));
    }

    [Fact]
    public async Task No_response_and_no_audit_row_holds_a_secret()
    {
        var ldap = await CreateLdapAsync();
        var oidc = await CreateEnabledOidcAsync();
        using var update = await _admin.PutAsync(At(ldap.Id, "ldap"), new { version = ldap.Version, settings = LdapInput(bindPassword: "yeni-parola-1") });
        var bodies = await update.Content.ReadAsStringAsync(Ct);
        foreach (var path in (string[])[Providers, At(ldap.Id), At(oidc.Id)])
        {
            using var response = await _admin.GetAsync(path);
            bodies += await response.Content.ReadAsStringAsync(Ct);
        }

        await using var db = factory.Database.CreateDbContext();
        var stored = await db.AuthProviders.AsNoTracking().Include(p => p.Ldap).Include(p => p.Oidc).ToListAsync(Ct);
        var audit = string.Join('\n', (await db.AuditEvents.AsNoTracking().ToListAsync(Ct)).Select(e => JsonSerializer.Serialize(e)));
        string[] secrets =
        [
            BindPassword, "yeni-parola-1", $"\"{FakeOidcServers.Secret}\"",
            stored.Single(p => p.Id == ldap.Id).Ldap!.BindPasswordProtected!, stored.Single(p => p.Id == oidc.Id).Oidc!.ClientSecretProtected!,
        ];
        Assert.All(secrets, secret =>
        {
            Assert.DoesNotContain(secret, bodies, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, audit, StringComparison.Ordinal);
        });
        Assert.Contains("\"hasBindPassword\":true", bodies, StringComparison.Ordinal);
        Assert.Contains("\"hasClientSecret\":true", bodies, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_change_is_audited_with_field_names_only()
    {
        var created = await CreateLdapAsync();

        await OkAsync(await _admin.PutAsync(At(created.Id, "ldap"), new { version = created.Version, settings = LdapInput(host: "dc9.sirket.local", bindPassword: "yeni-parola-1") }));

        var row = JsonSerializer.Serialize(Assert.Single(await AuditAsync(AuditActions.AuthProviderUpdated)));
        Assert.Contains("servers", row, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bindPassword", row, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dc9.sirket.local", row, StringComparison.Ordinal);
        Assert.DoesNotContain("baseDn", row, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_untested_provider_cannot_be_enabled()
    {
        var created = await CreateLdapAsync();

        await RefusedAsync(await _admin.PostAsync(At(created.Id, "enable"), new { version = created.Version }), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNotTested);

        Assert.False((await GetProviderAsync(created.Id)).IsEnabled);
    }

    [Fact]
    public async Task A_failed_test_is_reported_and_keeps_the_provider_off()
    {
        var created = await CreateLdapAsync();
        factory.LdapDirectory.TestResult = new(false, ErrorCodes.AuthLdapBindFailed);

        using var test = await _admin.PostAsync(At(created.Id, "test"));

        var result = await _admin.ReadJsonAsync<JsonElement>(test);
        Assert.Equal((false, ErrorCodes.AuthLdapBindFailed), (result.GetProperty("ok").GetBoolean(), result.GetProperty("errorCode").GetString()));
        var stored = await GetProviderAsync(created.Id);
        Assert.Equal((false, ErrorCodes.AuthLdapBindFailed), (stored.IsTested, stored.LastTestError));
        Assert.Single(await AuditAsync(AuditActions.AuthProviderTested));
    }

    [Fact]
    public async Task A_failed_test_of_an_enabled_provider_leaves_its_settings_unchanged()
    {
        var enabled = await AddLdapAsync(factory, "Merkez", Default("sirket.com"));
        var before = await GetProviderAsync(enabled.Id);
        factory.LdapDirectory.TestResult = new(false, ErrorCodes.AuthLdapBindFailed);

        await RefusedAsync(
            await _admin.PutAsync(At(enabled.Id, "ldap"), new { version = before.Version, settings = LdapInput("Yeni ad", "dc9.sirket.local") }),
            HttpStatusCode.Conflict, ErrorCodes.AuthLdapBindFailed);

        Assert.Equivalent(before, await GetProviderAsync(enabled.Id), strict: true);
        Assert.Single(await AuditAsync(AuditActions.AuthProviderTested));
        Assert.Empty(await AuditAsync(AuditActions.AuthProviderUpdated));
    }

    [Fact]
    public async Task A_passed_test_of_an_enabled_provider_stores_the_change_and_keeps_it_on()
    {
        var enabled = await AddLdapAsync(factory, "Merkez");
        var before = await GetProviderAsync(enabled.Id);

        var after = await OkAsync(await _admin.PutAsync(At(enabled.Id, "ldap"), new { version = before.Version, settings = LdapInput(host: "dc9.sirket.local") }));

        Assert.Equal((true, true, "dc9.sirket.local"), (after.IsEnabled, after.IsTested, after.Ldap!.Servers[0].Host));
    }

    [Fact]
    public async Task A_stored_secret_is_never_sent_to_a_new_address()
    {
        var ldap = await CreateLdapAsync();
        var oidc = await CreateEnabledOidcAsync();

        using var ldapMove = await _admin.PutAsync(At(ldap.Id, "ldap"), new { version = ldap.Version, settings = LdapInput(host: "baska.example", bindPassword: null) });
        using var oidcMove = await _admin.PutAsync(At(oidc.Id, "oidc"), new { version = oidc.Version, settings = OidcInput(authority: "https://baska.example", clientSecret: null) });

        Assert.Equal([ErrorCodes.Required], (await ApiClient.ReadFieldCodesAsync(ldapMove))["bindPassword"]);
        Assert.Equal([ErrorCodes.Required], (await ApiClient.ReadFieldCodesAsync(oidcMove))["clientSecret"]);
        await OkAsync(await _admin.PutAsync(At(ldap.Id, "ldap"), new { version = ldap.Version, settings = LdapInput("Yeni ad", bindPassword: null) }));
    }

    [Theory]
    [InlineData("http://sso.example")]
    [InlineData("https://user:pass@sso.example")]
    [InlineData("https://sso.example?x=1")]
    [InlineData("sso.example")]
    public async Task An_authority_must_be_a_plain_https_address(string authority)
    {
        using var response = await _admin.PostAsync(Providers + "/oidc", OidcInput(authority: authority));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("authority", (await ApiClient.ReadFieldCodesAsync(response)).Keys);
    }

    [Fact]
    public async Task A_verified_email_can_only_be_required_of_the_email_claim()
    {
        var input = OidcInput();
        input["emailClaim"] = "upn";

        using var refused = await _admin.PostAsync(Providers + "/oidc", input);
        input["requireVerifiedEmail"] = false;
        using var accepted = await _admin.PostAsync(Providers + "/oidc", input);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.Created), (refused.StatusCode, accepted.StatusCode));
        Assert.Contains(ErrorCodes.AuthProviderEmailClaimUnverifiable, (await ApiClient.ReadFieldCodesAsync(refused))["emailClaim"]);
    }

    [Theory]
    [InlineData("servers", null)]
    [InlineData("bindPassword", null)]
    [InlineData("emailAttribute", "mail)(objectClass=*")]
    [InlineData("timeoutSeconds", 0)]
    public async Task Ldap_input_is_checked(string field, object? value)
    {
        var input = LdapInput();
        input[field] = value;

        using var response = await _admin.PostAsync(Providers + "/ldap", input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, (await ApiClient.ReadFieldCodesAsync(response)).Keys);
    }

    [Fact]
    public async Task A_body_without_its_parts_is_a_bad_request()
    {
        var ldap = await CreateLdapAsync();

        using var noSettings = await _admin.PutAsync(At(ldap.Id, "ldap"), new { version = ldap.Version });
        using var emptyDomain = await _admin.PutAsync(At(ldap.Id, "domains"), new { version = ldap.Version, domains = new object?[] { null } });

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (noSettings.StatusCode, emptyDomain.StatusCode));
    }

    [Fact]
    public async Task A_name_is_used_once()
    {
        await CreateLdapAsync("Merkez");

        await RefusedAsync(await _admin.PostAsync(Providers + "/oidc", OidcInput("Merkez")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNameTaken);
    }

    [Fact]
    public async Task The_unique_id_attribute_is_fixed_once_people_are_linked()
    {
        var created = await CreateLdapAsync();
        await LinkAsync(_adminUser.Id, created.Id);
        var input = LdapInput();
        input["uniqueIdAttribute"] = "entryUUID";

        await RefusedAsync(await _admin.PutAsync(At(created.Id, "ldap"), new { version = created.Version, settings = input }), HttpStatusCode.Conflict, ErrorCodes.AuthProviderUniqueIdInUse);
    }

    [Fact]
    public async Task The_redirect_uri_names_the_provider_under_the_public_address()
    {
        var created = await OkAsync(await _admin.PostAsync(Providers + "/entra", new { displayName = "Alfa", tenantId = TenantA, clientId = "istemci-1", clientSecret = "gizli" }), HttpStatusCode.Created);

        Assert.EndsWith($"/api/v1/auth/oidc/{created.Id}/callback", created.RedirectUri, StringComparison.Ordinal);
        Assert.StartsWith("http", created.RedirectUri, StringComparison.Ordinal);
        Assert.Null((await CreateLdapAsync()).RedirectUri);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_domain_has_one_default_even_when_that_provider_is_off(bool ownerEnabled)
    {
        var owner = await AddLdapAsync(factory, "A", Default("sirket.com"));
        if (!ownerEnabled)
        {
            await OkAsync(await _admin.PostAsync(At(owner.Id, "disable"), new { version = (await GetProviderAsync(owner.Id)).Version }));
        }

        var other = await CreateLdapAsync("B");

        await RefusedAsync(await SetDomainsAsync(other, confirm: true, moveDefault: false, Default("Sirket.com")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderDomainDefaultTaken);
        Assert.Empty((await GetProviderAsync(other.Id)).Domains);
    }

    [Fact]
    public async Task The_default_of_a_domain_moves_in_one_request()
    {
        var owner = await AddLdapAsync(factory, "A", Default("sirket.com"), Default("diger.com"));
        var other = await CreateLdapAsync("B");

        var moved = await OkAsync(await SetDomainsAsync(other, confirm: true, moveDefault: true, Default("sirket.com")));

        Assert.Equal([Default("sirket.com")], moved.Domains);
        Assert.Equivalent(new[] { Alternative("sirket.com"), Default("diger.com") }, (await GetProviderAsync(owner.Id)).Domains, strict: true);
        Assert.Equal(2, (await AuditAsync(AuditActions.AuthProviderDomainsChanged)).Count);
    }

    [Fact]
    public async Task An_alternative_needs_the_confirmation_and_it_is_audited()
    {
        await AddLdapAsync(factory, "A", Default("sirket.com"));
        var other = await CreateLdapAsync("B");

        await RefusedAsync(await SetDomainsAsync(other, confirm: false, moveDefault: false, Alternative("sirket.com")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderAlternativeNotConfirmed);
        await RefusedAsync(await SetDomainsAsync(other, confirm: false, moveDefault: true, Default("sirket.com")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderAlternativeNotConfirmed);
        Assert.Empty(await AuditAsync(AuditActions.AuthProviderDomainsChanged));

        var mapped = await OkAsync(await SetDomainsAsync(other, confirm: true, moveDefault: false, Alternative("sirket.com")));
        var row = Assert.Single(await AuditAsync(AuditActions.AuthProviderDomainsChanged));
        Assert.Contains("confirmed", JsonSerializer.Serialize(row), StringComparison.OrdinalIgnoreCase);

        // A mapping that is already there was confirmed before.
        await OkAsync(await SetDomainsAsync(mapped, confirm: false, moveDefault: false, Alternative("sirket.com"), Default("yeni.com")));
    }

    [Fact]
    public async Task An_invalid_domain_is_refused()
    {
        var created = await CreateLdapAsync();

        await RefusedAsync(await SetDomainsAsync(created, confirm: false, moveDefault: false, Default("sirket")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderDomainInvalid);
    }

    [Fact]
    public async Task Only_a_disabled_provider_can_be_removed_and_its_users_stay()
    {
        var enabled = await AddLdapAsync(factory, "A", Default("sirket.com"));
        var linked = await TestUsers.CreateAsync(factory, UserRole.Employee, "ahmet@sirket.com");
        await LinkAsync(linked.Id, enabled.Id);
        var version = (await GetProviderAsync(enabled.Id)).Version;

        await RefusedAsync(await _admin.DeleteAsync($"{At(enabled.Id)}?version={version}"), HttpStatusCode.Conflict, ErrorCodes.AuthProviderEnabled);
        var disabled = await OkAsync(await _admin.PostAsync(At(enabled.Id, "disable"), new { version }));
        using var removed = await _admin.DeleteAsync($"{At(enabled.Id)}?version={disabled.Version}");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var db = factory.Database.CreateDbContext();
        Assert.False(await db.AuthProviders.AnyAsync(p => p.Id == enabled.Id, Ct));
        Assert.False(await db.ExternalIdentities.AnyAsync(Ct));
        Assert.True(await db.Users.AnyAsync(u => u.Id == linked.Id && u.IsActive, Ct));
        Assert.Single(await AuditAsync(AuditActions.AuthProviderRemoved));
    }

    [Fact]
    public async Task The_built_in_provider_is_never_removed_or_mapped()
    {
        var local = await GetProviderAsync(AuthProvider.LocalId);

        await RefusedAsync(await _admin.DeleteAsync($"{At(local.Id)}?version={local.Version}"), HttpStatusCode.Conflict, ErrorCodes.AuthProviderBuiltIn);
        await RefusedAsync(await SetDomainsAsync(local, confirm: false, moveDefault: false, Default("sirket.com")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderBuiltIn);
        await RefusedAsync(await _admin.PostAsync(At(local.Id, "test")), HttpStatusCode.Conflict, ErrorCodes.AuthProviderBuiltIn);
    }

    [Fact]
    public async Task Nothing_is_closed_or_removed_without_an_active_admin_who_has_a_local_password()
    {
        var enabled = await AddLdapAsync(factory, "A");
        var disabled = await CreateLdapAsync("B");
        await RemoveLocalPasswordsAsync();
        // A password of an employee or of an inactive admin does not count.
        await TestUsers.CreateAsync(factory, UserRole.Employee, "calisan@test.local");
        var inactive = await TestUsers.CreateAsync(factory, UserRole.Admin, "eski@test.local");
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.Id == inactive.Id, Ct)).Deactivate(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        foreach (var id in (Guid[])[AuthProvider.LocalId, enabled.Id])
        {
            var version = (await GetProviderAsync(id)).Version;
            await RefusedAsync(await _admin.PostAsync(At(id, "disable"), new { version }), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNoLocalAdmin);
        }

        await RefusedAsync(await _admin.DeleteAsync($"{At(disabled.Id)}?version={disabled.Version}"), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNoLocalAdmin);
    }

    [Fact]
    public async Task While_local_is_off_the_last_admin_with_a_password_stays_an_active_admin()
    {
        await using (var db = factory.Database.CreateDbContext())
        {
            db.Users.Add(User.CreateWithoutPassword("Entra", "Admin", "entra@test.local", UserRole.Admin, null, null, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        var local = await GetProviderAsync(AuthProvider.LocalId);
        Assert.False((await OkAsync(await _admin.PostAsync(At(local.Id, "disable"), new { version = local.Version }))).IsEnabled);
        var self = $"{UsersPath}/{_adminUser.Id}";
        var profile = new { version = _adminUser.Version, firstName = "Test", lastName = "User", email = _adminUser.Email, role = "employee" };

        using var user = await _admin.GetAsync(self);
        var version = (await _admin.ReadJsonAsync<JsonElement>(user)).GetProperty("version").GetUInt32();
        await RefusedAsync(await _admin.PostAsync(self + "/deactivate", new { version }), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNoLocalAdmin);
        await RefusedAsync(await _admin.PutAsync(self, profile with { version = version }), HttpStatusCode.Conflict, ErrorCodes.AuthProviderNoLocalAdmin);
    }

    [Fact]
    public async Task A_stale_version_is_refused_everywhere()
    {
        var created = await CreateLdapAsync();
        await OkAsync(await _admin.PutAsync(At(created.Id, "ldap"), new { version = created.Version, settings = LdapInput("Yeni ad") }));

        HttpResponseMessage[] stale =
        [
            await _admin.PutAsync(At(created.Id, "ldap"), new { version = created.Version, settings = LdapInput() }),
            await SetDomainsAsync(created, confirm: false, moveDefault: false, Default("sirket.com")),
            await _admin.PostAsync(At(created.Id, "enable"), new { version = created.Version }),
            await _admin.PostAsync(At(created.Id, "disable"), new { version = created.Version }),
            await _admin.DeleteAsync($"{At(created.Id)}?version={created.Version}"),
        ];
        foreach (var response in stale)
        {
            await RefusedAsync(response, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        }
    }

    [Fact]
    public async Task Enabling_and_editing_at_once_never_leaves_untested_settings_on()
    {
        var created = await CreateLdapAsync();
        using (await _admin.PostAsync(At(created.Id, "test")))
        {
        }

        var tested = await GetProviderAsync(created.Id);
        var answers = await Task.WhenAll(
            _admin.PostAsync(At(created.Id, "enable"), new { version = tested.Version }),
            _admin.PutAsync(At(created.Id, "ldap"), new { version = tested.Version, settings = LdapInput(host: "dc9.sirket.local") }));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(a => a.StatusCode).Order());
        var stored = await GetProviderAsync(created.Id);
        Assert.Equal(answers[0].StatusCode == HttpStatusCode.OK, stored.IsEnabled);
        Assert.Equal(stored.IsEnabled ? "dc1.sirket.local" : "dc9.sirket.local", stored.Ldap!.Servers[0].Host);
    }

    [Fact]
    public async Task A_change_is_used_by_the_next_sign_in()
    {
        var provider = await CreateEnabledOidcAsync();
        Assert.Contains("client_id=proteosm&", await StartAsync(provider.Id), StringComparison.Ordinal);

        var changed = await OkAsync(await _admin.PutAsync(At(provider.Id, "oidc"), new { version = provider.Version, settings = OidcInput(clientId: "yeni-istemci", clientSecret: null) }));
        Assert.Contains("client_id=yeni-istemci&", await StartAsync(provider.Id), StringComparison.Ordinal);

        await OkAsync(await _admin.PostAsync(At(provider.Id, "disable"), new { version = changed.Version }));
        Assert.StartsWith("/login", await StartAsync(provider.Id), StringComparison.Ordinal);
    }

    private async Task<string> StartAsync(Guid id)
    {
        using var start = await ApiClient.Create(factory).GetAsync($"/api/v1/auth/oidc/{id}/start");
        return start.Headers.Location!.OriginalString;
    }

    [Fact]
    public async Task The_order_is_changed_with_the_whole_list()
    {
        var a = await CreateLdapAsync("A");
        var b = await CreateLdapAsync("B");

        using var partial = await _admin.PutAsync(Providers + "/order", new { ids = new[] { b.Id, a.Id } });
        Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
        using var full = await _admin.PutAsync(Providers + "/order", new { ids = new[] { b.Id, AuthProvider.LocalId, a.Id } });

        Assert.Equal([b.Id, AuthProvider.LocalId, a.Id], (await _admin.ReadJsonAsync<List<Provider>>(full)).Select(p => p.Id));
    }

    [Fact]
    public async Task The_impact_counts_active_linked_users()
    {
        var provider = await AddLdapAsync(factory, "A");
        await LinkAsync((await TestUsers.CreateAsync(factory, UserRole.Employee, "bir@test.local")).Id, provider.Id);
        var gone = await TestUsers.CreateAsync(factory, UserRole.Employee, "iki@test.local");
        await LinkAsync(gone.Id, provider.Id);
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.Id == gone.Id, Ct)).Deactivate(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        using var impact = await _admin.GetAsync(At(provider.Id, "impact"));

        Assert.Equal(1, (await _admin.ReadJsonAsync<JsonElement>(impact)).GetProperty("linkedUsers").GetInt32());
    }

    [Fact]
    public async Task An_admin_sees_and_removes_the_identities_of_a_user_and_allows_another_link()
    {
        var provider = await AddLdapAsync(factory, "Merkez");
        var user = await TestUsers.CreateAsync(factory, UserRole.Employee, "bir@test.local");
        await LinkAsync(user.Id, provider.Id);
        var path = $"{UsersPath}/{user.Id}/identities";

        using var listed = await _admin.GetAsync(path);
        var before = await _admin.ReadJsonAsync<JsonElement>(listed);
        var identity = Assert.Single(before.GetProperty("items").EnumerateArray());
        Assert.Equal("Merkez", identity.GetProperty("providerName").GetString());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("linkAllowedUntil").ValueKind);

        // The identity belongs to the user in the path, not to any user.
        await RefusedAsync(await _admin.DeleteAsync($"{UsersPath}/{_adminUser.Id}/identities/{identity.GetProperty("id").GetGuid()}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        using var removed = await _admin.DeleteAsync($"{path}/{identity.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var allowed = await _admin.PostAsync($"{UsersPath}/{user.Id}/allow-identity-link");
        var after = await _admin.ReadJsonAsync<JsonElement>(allowed);

        Assert.Empty(after.GetProperty("items").EnumerateArray());
        Assert.True(after.GetProperty("linkAllowedUntil").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddHours(23));
        Assert.Single(await AuditAsync(AuditActions.UserIdentityUnlinked));
        Assert.Single(await AuditAsync(AuditActions.UserIdentityLinkAllowed));
    }

    [Theory]
    [InlineData(UserRole.ItStaff)]
    [InlineData(UserRole.Employee)]
    public async Task Only_admins_reach_the_providers(UserRole role)
    {
        var (client, _) = await ApiClient.LoginAsNewUserAsync(factory, role, "baska@test.local");

        HttpResponseMessage[] answers =
        [
            await client.GetAsync(Providers),
            await client.PostAsync(Providers + "/ldap", LdapInput()),
            await client.PostAsync(At(AuthProvider.LocalId, "disable"), new { version = 1 }),
            await client.PostAsync($"{UsersPath}/{_adminUser.Id}/allow-identity-link"),
        ];

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.Forbidden, a.StatusCode));
    }

    private sealed record Provider(
        Guid Id, AuthProviderType Type, string DisplayName, bool IsEnabled, bool IsTested, string? LastTestError, uint Version,
        string? RedirectUri, List<ProviderDomainValue> Domains, LdapPart? Ldap);

    private sealed record LdapPart(List<LdapServerAddress> Servers, bool HasBindPassword);
}
