using System.Security.Claims;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Tests.Auth;

public sealed class OidcIdentityMapperTests
{
    private const string Issuer = "https://idp.sirket.com/realms/a";

    private static OidcProviderSettings Settings(bool requireVerifiedEmail = true, OidcClaimMap? claims = null) =>
        AuthProvider.CreateOidc(
            "Keycloak",
            new OidcProviderValues(Issuer, null, "proteosm", "cipher", OidcProviderSettings.DefaultScopes, claims ?? OidcClaimMap.Standard, requireVerifiedEmail),
            DateTimeOffset.UnixEpoch).Oidc!;

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));

    private static (string, string)[] Base() =>
        [("iss", Issuer), ("sub", "abc-1"), ("given_name", "Ahmet"), ("family_name", "Yılmaz")];

    [Fact]
    public void The_account_is_the_subject_inside_the_issuer()
    {
        var settings = Settings();

        var identity = OidcIdentityMapper.Map(Principal([.. Base(), ("email", "ahmet@sirket.com"), ("email_verified", "true")]), settings);

        Assert.Equal(new DirectoryIdentity(settings.ProviderId, AuthorityKeys.Oidc(Issuer), "abc-1", "ahmet@sirket.com", "Ahmet", "Yılmaz"), identity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("")]
    [InlineData("1")]
    public void An_email_the_provider_does_not_call_verified_is_refused(string? verified)
    {
        (string, string)[] claim = verified is null ? [] : [("email_verified", verified)];

        Assert.Null(OidcIdentityMapper.Map(Principal([.. Base(), ("email", "ahmet@sirket.com"), .. claim]), Settings()));
    }

    [Fact]
    public void Two_different_answers_about_the_email_count_as_not_verified() =>
        Assert.Null(OidcIdentityMapper.Map(
            Principal([.. Base(), ("email", "ahmet@sirket.com"), ("email_verified", "true"), ("email_verified", "false")]), Settings()));

    [Fact]
    public void An_admin_can_accept_a_provider_that_sends_no_verification() =>
        Assert.NotNull(OidcIdentityMapper.Map(Principal([.. Base(), ("email", "ahmet@sirket.com")]), Settings(requireVerifiedEmail: false)));

    [Theory]
    [InlineData("iss")]
    [InlineData("sub")]
    [InlineData("email")]
    public void A_missing_required_claim_is_refused(string missing)
    {
        (string Type, string Value)[] all = [.. Base(), ("email", "ahmet@sirket.com"), ("email_verified", "true")];

        Assert.Null(OidcIdentityMapper.Map(Principal([.. all.Where(c => c.Type != missing)]), Settings()));
    }

    [Theory]
    [InlineData("upn")]
    [InlineData("preferred_username")]
    [InlineData("Email")]
    public void A_verified_email_says_nothing_about_another_claim(string emailClaim)
    {
        var claims = OidcClaimMap.Standard with { Email = emailClaim };

        Assert.Null(OidcIdentityMapper.Map(
            Principal([.. Base(), (emailClaim, "yonetici@sirket.com"), ("email", "saldirgan@sirket.com"), ("email_verified", "true")]), Settings(claims: claims)));
    }

    [Fact]
    public void The_claim_names_of_the_provider_are_used()
    {
        var claims = new OidcClaimMap("login", "mail", "ad", "soyad");

        var identity = OidcIdentityMapper.Map(
            Principal(("iss", Issuer), ("sub", "abc-1"), ("mail", "ahmet@sirket.com"), ("ad", "Ahmet"), ("soyad", "Yılmaz")), Settings(requireVerifiedEmail: false, claims));

        Assert.Equal(("ahmet@sirket.com", "Ahmet", "Yılmaz"), (identity?.Email, identity?.FirstName, identity?.LastName));
    }

    [Fact]
    public void Without_any_name_the_user_name_is_used()
    {
        var identity = OidcIdentityMapper.Map(
            Principal(("iss", Issuer), ("sub", "abc-1"), ("email", "ahmet@sirket.com"), ("email_verified", "true"), ("preferred_username", "ahmet")), Settings());

        Assert.Equal(("ahmet", string.Empty), (identity?.FirstName, identity?.LastName));
    }
}
