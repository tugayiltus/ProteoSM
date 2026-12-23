using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Auth;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;
using static ProteoSM.Api.IntegrationTests.Auth.TestProviders;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Who may be linked to an existing user, and which provider may sign in an email domain (ADR-0063).</summary>
[Collection(ApiCollection.Name)]
public sealed class IdentityLinkTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Email = "ahmet@sirket.com";
    private const string TenantA = "6f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f";
    private const string TenantB = "7f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_provider_that_the_domain_does_not_list_is_refused()
    {
        await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var other = await AddLdapAsync(factory, "B", Default("fabrika.com"));

        await RefusedAsync(Ldap(other), DirectorySignInHandler.ReasonDomain);

        await using var db = factory.Database.CreateDbContext();
        Assert.False(await db.Users.AnyAsync(u => u.NormalizedEmail == Email, Ct));
    }

    [Fact]
    public async Task A_known_identity_is_refused_too_once_its_domain_belongs_to_another_provider()
    {
        var ldap = await AddLdapAsync(factory, "B");
        await SignInAsync(Ldap(ldap));
        await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));

        await RefusedAsync(Ldap(ldap), DirectorySignInHandler.ReasonDomain);
    }

    [Fact]
    public async Task A_disabled_provider_still_holds_its_domain()
    {
        var owner = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        await DisableAsync(owner);
        var ldap = await AddLdapAsync(factory, "B");

        await RefusedAsync(Ldap(ldap), DirectorySignInHandler.ReasonDomain);
    }

    [Fact]
    public async Task A_disabled_provider_signs_no_one_in()
    {
        var entra = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        await SignInAsync(Entra(entra, TenantA));
        await DisableAsync(entra);

        await RefusedAsync(Entra(entra, TenantA), DirectorySignInHandler.ReasonProvider);
    }

    [Fact]
    public async Task Openid_connect_needs_a_listed_domain_and_ldap_does_not()
    {
        var entra = await AddEntraAsync(factory, "A", TenantA, Default("baska.com"));
        var ldap = await AddLdapAsync(factory, "B");

        await RefusedAsync(Entra(entra, TenantA), DirectorySignInHandler.ReasonDomain);
        await SignInAsync(Ldap(ldap));
    }

    [Fact]
    public async Task An_authorised_alternative_creates_a_new_employee_and_signs_in_again()
    {
        await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var ldap = await AddLdapAsync(factory, "B", Alternative("sirket.com"));

        var first = await SignInAsync(Ldap(ldap));
        var second = await SignInAsync(Ldap(ldap));

        Assert.Equal((first.UserId, UserRole.Employee), (second.UserId, second.Role));
    }

    [Fact]
    public async Task An_alternative_links_an_existing_user_only_with_permission()
    {
        await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var ldap = await AddLdapAsync(factory, "B", Alternative("sirket.com"));
        var user = await TestUsers.CreateAsync(factory, UserRole.Employee, Email);

        await RefusedAsync(Ldap(ldap), DirectorySignInHandler.ReasonLink);
        await AllowLinkAsync(user.Id, DateTimeOffset.UtcNow);

        Assert.Equal(user.Id, (await SignInAsync(Ldap(ldap))).UserId);
    }

    [Fact]
    public async Task An_admin_with_a_local_password_is_linked_only_with_permission_and_only_once()
    {
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var b = await AddEntraAsync(factory, "B", TenantB, Alternative("sirket.com"));
        var admin = await TestUsers.CreateAsync(factory, UserRole.Admin, Email);

        await RefusedAsync(Entra(a, TenantA), DirectorySignInHandler.ReasonLink);
        await AllowLinkAsync(admin.Id, DateTimeOffset.UtcNow);
        var session = await SignInAsync(Entra(a, TenantA));

        Assert.Equal((admin.Id, UserRole.Admin), (session.UserId, session.Role));
        await RefusedAsync(Entra(b, TenantB), DirectorySignInHandler.ReasonLink);
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(admin.PasswordHash, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == admin.Id, Ct)).PasswordHash);
    }

    [Fact]
    public async Task A_second_identity_needs_permission_even_from_the_default_provider()
    {
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var ldap = await AddLdapAsync(factory, "B", Alternative("sirket.com"));
        var first = await SignInAsync(Ldap(ldap));

        await RefusedAsync(Entra(a, TenantA), DirectorySignInHandler.ReasonLink);
        await AllowLinkAsync(first.UserId, DateTimeOffset.UtcNow);

        Assert.Equal(first.UserId, (await SignInAsync(Entra(a, TenantA))).UserId);
        Assert.Equal(first.UserId, (await SignInAsync(Ldap(ldap))).UserId);
    }

    [Fact]
    public async Task The_permission_ends_after_24_hours()
    {
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var admin = await TestUsers.CreateAsync(factory, UserRole.Admin, Email);
        await AllowLinkAsync(admin.Id, DateTimeOffset.UtcNow - User.IdentityLinkPermissionDuration - TimeSpan.FromMinutes(1));

        await RefusedAsync(Entra(a, TenantA), DirectorySignInHandler.ReasonLink);
    }

    [Fact]
    public async Task The_permission_does_not_lift_the_domain_rule()
    {
        await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var ldap = await AddLdapAsync(factory, "B");
        var user = await TestUsers.CreateAsync(factory, UserRole.Employee, Email);
        await AllowLinkAsync(user.Id, DateTimeOffset.UtcNow);

        await RefusedAsync(Ldap(ldap), DirectorySignInHandler.ReasonDomain);
    }

    [Fact]
    public async Task Another_account_of_the_same_directory_is_refused_even_with_permission()
    {
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var session = await SignInAsync(Entra(a, TenantA));
        await AllowLinkAsync(session.UserId, DateTimeOffset.UtcNow);

        await RefusedAsync(Entra(a, TenantA, subject: "oid-2"), DirectorySignInHandler.ReasonLink);
    }

    [Fact]
    public async Task The_same_subject_in_two_tenants_is_two_people()
    {
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));
        var b = await AddEntraAsync(factory, "B", TenantB, Default("fabrika.com"));

        var first = await SignInAsync(Entra(a, TenantA));
        var second = await SignInAsync(Entra(b, TenantB, email: "ahmet@fabrika.com"));

        Assert.NotEqual(first.UserId, second.UserId);
    }

    [Fact]
    public async Task Parallel_first_sign_ins_create_one_user()
    {
        const int attempts = 6;
        var a = await AddEntraAsync(factory, "A", TenantA, Default("sirket.com"));

        var sessions = await Task.WhenAll(Enumerable.Range(0, attempts).Select(_ => SignInAsync(Entra(a, TenantA))));

        Assert.Single(sessions.Select(s => s.UserId).Distinct());
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(1, await db.ExternalIdentities.CountAsync(Ct));
    }

    private static DirectoryIdentity Entra(AuthProvider provider, string tenantId, string subject = "oid-1", string email = Email) =>
        new(provider.Id, AuthorityKeys.Entra(tenantId), subject, email, "Ahmet", "Yılmaz");

    private static DirectoryIdentity Ldap(AuthProvider provider) =>
        new(provider.Id, AuthorityKeys.Ldap(provider.Id), "guid-1", Email, "Ahmet", "Yılmaz");

    private async Task<SessionUser> SignInAsync(DirectoryIdentity identity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DirectorySignInHandler>().HandleAsync(identity, Ct);
    }

    /// <summary>Refused with the general error, audited with the reason, and nothing linked or created.</summary>
    private async Task RefusedAsync(DirectoryIdentity identity, string reason)
    {
        await using var db = factory.Database.CreateDbContext();
        var before = (await db.Users.CountAsync(Ct), await db.ExternalIdentities.CountAsync(Ct));

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => SignInAsync(identity));

        Assert.Equal(before, (await db.Users.CountAsync(Ct), await db.ExternalIdentities.CountAsync(Ct)));
        var refusal = await db.AuditEvents.AsNoTracking().Where(a => a.Action == AuditActions.LoginFailed).OrderByDescending(a => a.Id).FirstAsync(Ct);
        Assert.Contains($"\"{reason}\"", refusal.NewValues, StringComparison.Ordinal);
    }

    private async Task AllowLinkAsync(Guid userId, DateTimeOffset at)
    {
        await using var db = factory.Database.CreateDbContext();
        (await db.Users.SingleAsync(u => u.Id == userId, Ct)).AllowIdentityLink(at);
        await db.SaveChangesAsync(Ct);
    }

    private async Task DisableAsync(AuthProvider provider)
    {
        await using var db = factory.Database.CreateDbContext();
        (await db.AuthProviders.SingleAsync(p => p.Id == provider.Id, Ct)).Disable(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(Ct);
    }
}
