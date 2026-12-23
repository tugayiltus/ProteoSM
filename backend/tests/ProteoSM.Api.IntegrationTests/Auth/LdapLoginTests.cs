using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Auth;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Common;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Active Directory sign-in through the LDAP port (fake directory; ADR-0063).</summary>
[Collection(ApiCollection4.Name)]
public sealed class LdapLoginTests(ApiFactory factory) : IAsyncLifetime
{
    private const string LdapLoginPath = "/api/v1/auth/login/ldap";
    private const string Password = "AdŞifresi-2026";
    private const int LockThreshold = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.LdapDirectory.Reset();
        factory.LdapDirectory.Add("ahmet.yilmaz", "Ahmet.Yilmaz@sirket.com", Password);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Guid _providerId;

    private async Task EnableLdapAsync() => _providerId = (await TestProviders.AddLdapAsync(factory, "Active Directory")).Id;

    private Task<HttpResponseMessage> LoginAsync(ApiClient client, string identifier, string password) =>
        client.PostAsync(LdapLoginPath, new { providerId = _providerId, identifier, password });

    [Fact]
    public async Task The_windows_user_name_and_the_email_sign_in_the_same_person()
    {
        await EnableLdapAsync();

        using var byName = await LoginAsync(ApiClient.Create(factory), "ahmet.yilmaz", Password);
        using var byEmail = await LoginAsync(ApiClient.Create(factory), "AHMET.YILMAZ@sirket.com", Password);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (byName.StatusCode, byEmail.StatusCode));
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(1, await db.Users.CountAsync(u => u.NormalizedEmail == "ahmet.yilmaz@sirket.com", Ct));
    }

    [Fact]
    public async Task A_session_follows_a_good_sign_in()
    {
        await EnableLdapAsync();
        var client = ApiClient.Create(factory);

        using var login = await LoginAsync(client, "ahmet.yilmaz", Password);
        using var me = await client.GetAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_name_and_an_unknown_name_answers_the_same()
    {
        await EnableLdapAsync();
        var client = ApiClient.Create(factory);
        for (var i = 0; i < LockThreshold; i++)
        {
            using var wrong = await LoginAsync(client, "ahmet.yilmaz", "yanlış");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using var locked = await LoginAsync(client, "ahmet.yilmaz", Password);
        using var unknown = await LoginAsync(client, "kimse", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(await ApiClient.ReadCodeAsync(locked), await ApiClient.ReadCodeAsync(unknown));
    }

    [Fact]
    public async Task An_unreachable_directory_is_reported_as_unavailable()
    {
        await EnableLdapAsync();
        factory.LdapDirectory.IsDown = true;

        using var login = await LoginAsync(ApiClient.Create(factory), "ahmet.yilmaz", Password);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, login.StatusCode);
        Assert.Equal(ErrorCodes.AuthDirectoryUnavailable, await ApiClient.ReadCodeAsync(login));
    }

    [Fact]
    public async Task The_ldap_login_is_closed_without_a_known_provider()
    {
        using var login = await LoginAsync(ApiClient.Create(factory), "ahmet.yilmaz", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Switching_between_name_and_email_does_not_give_more_attempts()
    {
        await EnableLdapAsync();
        var client = ApiClient.Create(factory);
        string[] aliases = ["ahmet.yilmaz", "ahmet.yilmaz@sirket.com", "AHMET.YILMAZ"];
        for (var i = 0; i < LockThreshold; i++)
        {
            using var wrong = await LoginAsync(client, aliases[i % aliases.Length], "yanlış");
        }

        using var right = await LoginAsync(client, "Ahmet.Yilmaz@sirket.com", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
    }

    [Fact]
    public async Task Parallel_attempts_never_exceed_the_limit()
    {
        await EnableLdapAsync();
        const int Parallel = 20;

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => LoginAsync(ApiClient.Create(factory), "ahmet.yilmaz", "yanlış")));
        using var right = await LoginAsync(ApiClient.Create(factory), "ahmet.yilmaz", Password);

        Assert.True(factory.LdapDirectory.BindAttempts <= LockThreshold, $"{factory.LdapDirectory.BindAttempts} binds reached the directory.");
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Three_directories_sign_in_their_own_person_with_the_same_user_name()
    {
        var providers = await ThreeDirectoriesAsync();

        var users = new List<Guid>();
        foreach (var (id, number) in providers)
        {
            users.Add((await SignInAsync(id, "ayse", $"şifre-{number}")).UserId);
        }

        Assert.Equal(providers.Count, users.Distinct().Count());
    }

    [Fact]
    public async Task A_wrong_password_is_tried_at_the_chosen_directory_only()
    {
        var providers = await ThreeDirectoriesAsync();
        var chosen = providers[1].Id;

        // The password of the first directory: right there, wrong at the chosen one.
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => SignInAsync(chosen, "ayse", "şifre-0"));

        Assert.Equal([chosen], factory.LdapDirectory.CalledProviders.Distinct());
        Assert.Equal(1, factory.LdapDirectory.BindAttempts);
    }

    [Fact]
    public async Task A_lock_at_one_directory_does_not_lock_the_name_at_another()
    {
        var providers = await ThreeDirectoriesAsync();
        for (var i = 0; i < LockThreshold; i++)
        {
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => SignInAsync(providers[0].Id, "ayse", "yanlış"));
        }

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => SignInAsync(providers[0].Id, "ayse", "şifre-0"));
        await SignInAsync(providers[1].Id, "ayse", "şifre-1");
    }

    [Fact]
    public async Task A_disabled_directory_is_never_called()
    {
        var provider = await TestProviders.AddLdapAsync(factory, "Kapalı");
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.AuthProviders.SingleAsync(p => p.Id == provider.Id, Ct)).Disable(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => SignInAsync(provider.Id, "ahmet.yilmaz", Password));

        Assert.Empty(factory.LdapDirectory.CalledProviders);
    }

    private async Task<List<(Guid Id, int Number)>> ThreeDirectoriesAsync()
    {
        const int count = 3;
        var providers = new List<(Guid, int)>();
        for (var i = 0; i < count; i++)
        {
            var provider = await TestProviders.AddLdapAsync(factory, $"Dizin {i}", TestProviders.Default($"dizin{i}.com"));
            factory.LdapDirectory.Add("ayse", $"ayse@dizin{i}.com", $"şifre-{i}", providerId: provider.Id);
            providers.Add((provider.Id, i));
        }

        return providers;
    }

    private async Task<SessionUser> SignInAsync(Guid providerId, string identifier, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LdapLoginHandler>().HandleAsync(new LdapLoginCommand(providerId, identifier, password), Ct);
    }
}
