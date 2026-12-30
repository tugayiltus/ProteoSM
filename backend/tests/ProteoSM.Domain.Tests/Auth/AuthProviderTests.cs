using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Tests.Auth;

public sealed class AuthProviderTests
{
    private const string Secret = "protected-1";
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static LdapProviderValues LdapValues(string host = "dc1.sirket.local", string? secret = Secret, string uniqueId = "objectGUID") =>
        new([new LdapServerAddress(host, 636)], LdapSecurity.Ldaps, "DC=sirket,DC=local", "CN=svc,DC=sirket,DC=local", secret, null,
            LdapAttributeMap.ActiveDirectory with { UniqueId = uniqueId }, 10);

    private static OidcProviderValues OidcValues(string clientId = "client", string? secret = Secret) =>
        new("https://id.firma.com", null, clientId, secret, ["openid", "profile", "email"], OidcClaimMap.Standard, true);

    private static AuthProvider Ldap() => AuthProvider.CreateLdap("Merkez AD", LdapValues(), Now);

    [Fact]
    public void An_untested_provider_cannot_be_enabled()
    {
        var provider = Ldap();
        var error = Assert.Throws<DomainException>(() => provider.Enable(Now));
        Assert.Equal(ErrorCodes.AuthProviderNotTested, error.Code);
        Assert.False(provider.IsEnabled);

        provider.RecordTest(ok: true, errorCode: null, Now);
        provider.Enable(Now);
        Assert.True(provider.IsEnabled);
        Assert.Equal(Now, provider.LastSuccessfulTestAt);
    }

    [Fact]
    public void A_settings_change_needs_a_new_test()
    {
        var provider = Ldap();
        provider.RecordTest(ok: true, errorCode: null, Now);
        var before = provider.ConfigVersion;

        provider.UpdateLdap(LdapValues("dc2.sirket.local"), Now);

        Assert.Equal(before + 1, provider.ConfigVersion);
        Assert.False(provider.IsTested);
    }

    [Fact]
    public void A_name_order_or_domain_change_keeps_the_test()
    {
        var provider = Ldap();
        provider.RecordTest(ok: true, errorCode: null, Now);

        provider.Rename(" Fabrika AD ", Now);
        provider.MoveTo(4, Now);
        provider.SetDomains([new("sirket.com", IsDefault: true)], Now);

        Assert.True(provider.IsTested);
        Assert.Equal("Fabrika AD", provider.DisplayName);
    }

    [Fact]
    public void A_failed_test_takes_the_approval_back_and_keeps_the_last_success()
    {
        var provider = Ldap();
        provider.RecordTest(ok: true, errorCode: null, Now);
        provider.RecordTest(ok: false, ErrorCodes.AuthLdapBindFailed, Now.AddHours(1));

        Assert.False(provider.IsTested);
        Assert.Equal(ErrorCodes.AuthLdapBindFailed, provider.LastTestError);
        Assert.Equal(Now, provider.LastSuccessfulTestAt);
    }

    [Fact]
    public void A_missing_secret_keeps_the_stored_one()
    {
        var ldap = Ldap();
        ldap.UpdateLdap(LdapValues(secret: null), Now);
        Assert.Equal(Secret, ldap.Ldap!.BindPasswordProtected);

        var oidc = AuthProvider.CreateOidc("Firma", OidcValues(), Now);
        oidc.UpdateOidc(OidcValues("other", secret: null), Now);
        Assert.Equal(Secret, oidc.Oidc!.ClientSecretProtected);
        Assert.Equal("other", oidc.Oidc.ClientId);
    }

    [Theory]
    [InlineData("mail")]
    [InlineData("UID")]
    [InlineData("cn")]
    [InlineData("sAMAccountName")]
    [InlineData("userPrincipalName")]
    public void An_attribute_that_can_change_is_not_a_unique_id(string attribute)
    {
        var error = Assert.Throws<DomainException>(() => AuthProvider.CreateLdap("AD", LdapValues(uniqueId: attribute), Now));
        Assert.Equal(ErrorCodes.AuthLdapUniqueIdNotPermanent, error.Code);
    }

    [Fact]
    public void Servers_keep_their_order()
    {
        var values = LdapValues() with { Servers = [new("dc2.sirket.local", 636), new("dc1.sirket.local", 3269)] };
        var provider = AuthProvider.CreateLdap("AD", values, Now);
        Assert.Equal(["dc2.sirket.local", "dc1.sirket.local"], provider.Ldap!.Servers.OrderBy(s => s.Position).Select(s => s.Host));
    }

    [Fact]
    public void Domains_are_stored_once_in_one_form()
    {
        var provider = Ldap();
        provider.SetDomains([new("@Sirket.com ", IsDefault: false), new("sirket.com.", IsDefault: true), new("Şirket.com", IsDefault: false)], Now);
        Assert.Equal(["sirket.com", "xn--irket-idb.com"], provider.Domains.Select(d => d.Domain));
    }

    [Fact]
    public void A_repeated_domain_is_kept_once_and_stays_the_default()
    {
        var provider = Ldap();

        provider.SetDomains([new("a.com", IsDefault: true), new("A.com", IsDefault: false), new("b.com", IsDefault: false)], Now);

        Assert.Equal([("a.com", true), ("b.com", false)], provider.Domains.Select(d => (d.Domain, d.IsDefault)));
    }

    [Fact]
    public void A_kept_domain_can_become_an_alternative()
    {
        var provider = Ldap();
        provider.SetDomains([new("a.com", IsDefault: true)], Now);

        provider.SetDomains([new("a.com", IsDefault: false)], Now);

        Assert.False(Assert.Single(provider.Domains).IsDefault);
    }

    [Fact]
    public void An_invalid_domain_is_refused()
    {
        var error = Assert.Throws<DomainException>(() => Ldap().SetDomains([new("not a domain", IsDefault: true)], Now));
        Assert.Equal(ErrorCodes.AuthProviderDomainInvalid, error.Code);
    }

    [Theory]
    [InlineData("ali@Sirket.com", "sirket.com")]
    [InlineData("ali", null)]
    [InlineData("RCEN\\ali", null)]
    [InlineData("@sirket.com", null)]
    [InlineData("ali veli@", null)]
    [InlineData("", null)]
    public void The_domain_of_a_typed_name(string identifier, string? expected) => Assert.Equal(expected, EmailDomain.Of(identifier));

    [Fact]
    public void Authority_keys_separate_tenants_and_providers()
    {
        var id = new Guid("0193e000-0000-7000-8000-000000000001");
        Assert.Equal("entra:6f1c2b5e", AuthorityKeys.Entra("6F1C2B5E"));
        Assert.Equal("ldap:0193e000-0000-7000-8000-000000000001", AuthorityKeys.Ldap(id));
        Assert.Equal("oidc:https://id.firma.com/Realm", AuthorityKeys.Oidc("https://id.firma.com/Realm"));
    }
}
