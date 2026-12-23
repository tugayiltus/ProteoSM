using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ProteoSM.Api.Auth;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;
using ProteoSM.Infrastructure.Identity;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>
/// Microsoft Entra sign-in end to end against a local OpenID Connect server (mock-oauth2-server,
/// deploy/test-directory/compose.yaml): the real handler runs the code flow with PKCE, redeems the code over the network
/// and validates the signed token; refusals must end at the login page (ADR-0030). Skipped unless PROTEOSM_TEST_OIDC_URL
/// and PROTEOSM_TEST_OIDC_TENANT are set (tools/directory-contract-test.sh): CI has no such server.
/// </summary>
public sealed partial class OidcContractTests(OidcContractFixture fixture) : IClassFixture<OidcContractFixture>, IAsyncLifetime
{
    private const string OidcPath = "/api/v1/auth/oidc";
    private const string ProvidersPath = "/api/v1/admin/auth-providers";
    private const string AfterSignIn = "/";
    private const string PkceChallengeParameter = "code_challenge=";
    private const string PkceMethodParameter = "code_challenge_method=S256";
    private const string EmailProperty = "email";
    private const string OkProperty = "ok";
    private const string NoServer = "No local OIDC server configured (tools/directory-contract-test.sh).";

    // Client ids and identities shaped by the oidc service's JSON_CONFIG in deploy/test-directory/compose.yaml.
    private const string MemberClient = "proteosm-member";
    private const string OtherTenantClient = "proteosm-other-tenant";
    private const string ForeignDomainClient = "proteosm-foreign-domain";
    private const string PartnerClient = "proteosm-partner";
    private const string MemberEmail = "deniz.test@proteosm-test.example";
    private const string ForeignDomainEmail = "deniz.test@baska-alan.example";
    private const string PartnerEmail = "defne.ortak@ortak-test.example";
    private const string AllowedDomain = "proteosm-test.example";
    private const string PartnerDomain = "ortak-test.example";
    private const string ClientSecret = "test-client-secret";
    private const string AdminEmail = "yonetici@proteosm-test.example";

    /// <summary>Nothing listens on port 1 (tcpmux) on a developer machine: the connection is refused at once.</summary>
    private static readonly Uri WrongAuthority = new("http://127.0.0.1:1/");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (fixture.Factory is { } factory)
        {
            await factory.ResetAsync();
            factory.Configuration.Tamper = OidcTamper.None;
            factory.Outcome.Reset();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_member_signs_in_with_the_code_flow_and_pkce_and_holds_a_proteosm_session()
    {
        var factory = Factory();
        var providerId = await UseEntraAsync(factory, MemberClient);
        var client = ApiClient.Create(factory);

        using var callback = await SignInAsync(client, providerId);
        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.Equal((HttpStatusCode.Redirect, AfterSignIn), (callback.StatusCode, callback.Headers.Location?.OriginalString));
        Assert.Null(factory.Outcome.Failure);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(MemberEmail, (await client.ReadJsonAsync<JsonElement>(me)).GetProperty(EmailProperty).GetString());
    }

    [Fact]
    public async Task A_token_of_another_tenant_is_refused_for_its_tenant()
    {
        var factory = Factory();
        var providerId = await UseEntraAsync(factory, OtherTenantClient);

        await AssertRefusedAsync(factory, providerId);

        var token = AssertValidTokenRefusedByProteoSM(factory);
        var tenant = token.FindFirst(EntraIdentityMapper.TenantClaim)?.Value;
        Assert.NotNull(tenant);
        Assert.NotEqual(factory.OidcServer.Tenant, tenant, StringComparer.OrdinalIgnoreCase);
        // The tenant is the only fault: with its own tenant configured, the same token would be accepted.
        Assert.Null(EntraIdentityMapper.Map(token, Guid.Empty, factory.OidcServer.Tenant));
        Assert.NotNull(EntraIdentityMapper.Map(token, Guid.Empty, tenant));
        Assert.False(await UserExistsAsync(factory, MemberEmail));
    }

    [Fact]
    public async Task A_sign_in_name_outside_the_allowed_domains_is_refused_for_its_domain()
    {
        var factory = Factory();
        var providerId = await UseEntraAsync(factory, ForeignDomainClient);

        await AssertRefusedAsync(factory, providerId);

        var token = AssertValidTokenRefusedByProteoSM(factory);
        Assert.Equal(factory.OidcServer.Tenant, token.FindFirst(EntraIdentityMapper.TenantClaim)?.Value, StringComparer.OrdinalIgnoreCase);
        // The domain is the only fault: the mapper itself accepts the token.
        Assert.NotNull(EntraIdentityMapper.Map(token, Guid.Empty, factory.OidcServer.Tenant));
        Assert.False(await UserExistsAsync(factory, ForeignDomainEmail));
    }

    [Fact]
    public async Task A_token_with_a_bad_signature_is_refused_for_its_signature()
    {
        var factory = Factory();
        var providerId = await UseEntraAsync(factory, MemberClient);
        factory.Configuration.Tamper = OidcTamper.ForeignSigningKey;

        await AssertRefusedAsync(factory, providerId);

        // SecurityTokenSignatureKeyNotFoundException derives from this one, so both signature outcomes count.
        AssertTokenRejectedFor<SecurityTokenInvalidSignatureException>(factory);
        Assert.False(await UserExistsAsync(factory, MemberEmail));
    }

    [Fact]
    public async Task A_token_from_another_issuer_is_refused_for_its_issuer()
    {
        var factory = Factory();
        var providerId = await UseEntraAsync(factory, MemberClient);
        factory.Configuration.Tamper = OidcTamper.ForeignIssuer;

        await AssertRefusedAsync(factory, providerId);

        AssertTokenRejectedFor<SecurityTokenInvalidIssuerException>(factory);
        Assert.False(await UserExistsAsync(factory, MemberEmail));
    }

    /// <summary>Both issuers give out the same oid on purpose: a person is the provider plus the id, never the id alone.</summary>
    [Fact]
    public async Task Members_of_two_issuers_with_the_same_id_are_two_people()
    {
        var factory = Factory();
        var (own, partner) = (await UseEntraAsync(factory, MemberClient), await UsePartnerAsync(factory));

        using var member = await SignInAsync(ApiClient.Create(factory), own);
        using var guest = await SignInAsync(ApiClient.Create(factory), partner);

        Assert.Equal((AfterSignIn, AfterSignIn), (member.Headers.Location?.OriginalString, guest.Headers.Location?.OriginalString));
        await using var db = factory.Database.CreateDbContext();
        var identities = await db.ExternalIdentities.OrderBy(i => i.ProviderId == partner).ToListAsync(Ct);
        Assert.Equal([own, partner], identities.Select(i => i.ProviderId));
        Assert.Equal(2, identities.Select(i => i.UserId).Distinct().Count());
        Assert.True(await UserExistsAsync(factory, MemberEmail) && await UserExistsAsync(factory, PartnerEmail));
    }

    [Fact]
    public async Task An_answer_of_one_issuer_is_refused_at_the_callback_of_the_other()
    {
        var factory = Factory();
        var (own, partner) = (await UseEntraAsync(factory, MemberClient), await UsePartnerAsync(factory));

        await AssertRefusedAsync(factory, partner, answerTo: own);

        Assert.Null(factory.Outcome.ValidatedPrincipal);
        Assert.False(await UserExistsAsync(factory, PartnerEmail));
    }

    [Fact]
    public async Task The_connection_test_passes_against_the_server()
    {
        var factory = Factory();
        var (admin, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, AdminEmail);
        var providerId = await UseEntraAsync(factory, MemberClient);

        using var response = await admin.PostAsync($"{ProvidersPath}/{providerId}/test");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await admin.ReadJsonAsync<JsonElement>(response);
        Assert.True(body.GetProperty(OkProperty).GetBoolean(), body.ToString());
    }

    [Fact]
    public async Task The_connection_test_fails_cleanly_against_a_wrong_authority()
    {
        var server = Factory().OidcServer;
        using var http = new HttpClient(new MicrosoftAuthorityRewrite(WrongAuthority));

        var result = await new EntraConnectionTester(http).TestAsync(server.Tenant, MemberClient, ClientSecret, Ct);

        Assert.Equal((false, (string?)ErrorCodes.AuthDirectoryUnavailable), result);
    }

    private OidcContractFactory Factory()
    {
        Assert.SkipWhen(fixture.Factory is null, NoServer);
        return fixture.Factory!;
    }

    /// <summary>The login provider as an admin would leave it: Entra for the local tenant and this client, tested and enabled.</summary>
    private static async Task<Guid> UseEntraAsync(OidcContractFactory factory, string clientId) =>
        (await TestProviders.AddEntraAsync(factory, "Microsoft", factory.OidcServer.Tenant, clientId, ClientSecret, TestProviders.Default(AllowedDomain))).Id;

    private static async Task<Guid> UsePartnerAsync(OidcContractFactory factory) =>
        (await TestProviders.AddEntraAsync(factory, "Ortak", factory.OidcServer.PartnerTenant, PartnerClient, ClientSecret, TestProviders.Default(PartnerDomain))).Id;

    /// <summary>
    /// The browser's part of the code flow: the start redirect (with a PKCE challenge), the server's authorize answer,
    /// then the callback on the API. The handler asks for form_post; a plain redirect answer is followed as well.
    /// </summary>
    /// <param name="client">The browser session.</param>
    /// <param name="providerId">The provider whose sign-in starts.</param>
    /// <param name="answerTo">The provider whose callback gets the answer; the same one unless a test mixes them up.</param>
    private static async Task<HttpResponseMessage> SignInAsync(ApiClient client, Guid providerId, Guid? answerTo = null)
    {
        using var start = await client.GetAsync($"{OidcPath}/{providerId}/start");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var authorize = start.Headers.Location!;
        Assert.Contains(PkceChallengeParameter, authorize.Query, StringComparison.Ordinal);
        Assert.Contains(PkceMethodParameter, authorize.Query, StringComparison.Ordinal);

        using var browser = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var answer = await browser.GetAsync(authorize, Ct);
        if (answer.Headers.Location is { } redirect)
        {
            return await client.GetAsync(CallbackPath(redirect));
        }

        answer.EnsureSuccessStatusCode();
        var html = await answer.Content.ReadAsStringAsync(Ct);
        var action = new Uri(WebUtility.HtmlDecode(FormAction().Match(html).Groups["action"].Value));
        var fields = FormField().Matches(html).ToDictionary(m => m.Groups["name"].Value, m => WebUtility.HtmlDecode(m.Groups["value"].Value));
        using var form = new FormUrlEncodedContent(fields);
        return await client.Http.PostAsync(CallbackPath(action), form, Ct);

        string CallbackPath(Uri callback)
        {
            Assert.Contains(providerId.ToString(), callback.PathAndQuery, StringComparison.OrdinalIgnoreCase);
            return callback.PathAndQuery.Replace(providerId.ToString(), (answerTo ?? providerId).ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task AssertRefusedAsync(OidcContractFactory factory, Guid providerId, Guid? answerTo = null)
    {
        var client = ApiClient.Create(factory);

        using var callback = await SignInAsync(client, providerId, answerTo);
        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.Equal((HttpStatusCode.Redirect, OidcAuthentication.ErrorRedirect), (callback.StatusCode, callback.Headers.Location?.OriginalString));
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    /// <summary>
    /// The token passed the handler's validation (signature, issuer, audience, nonce, PKCE redemption) and ProteoSM's own
    /// checks refused it. Any earlier failure, such as a broken token exchange, fails here instead of passing as a refusal.
    /// </summary>
    private static ClaimsPrincipal AssertValidTokenRefusedByProteoSM(OidcContractFactory factory)
    {
        Assert.Null(factory.Outcome.Failure);
        return Assert.IsType<ClaimsPrincipal>(factory.Outcome.ValidatedPrincipal);
    }

    /// <summary>The handler rejected the token itself, for exactly this reason; ProteoSM's checks never saw it.</summary>
    private static void AssertTokenRejectedFor<TException>(OidcContractFactory factory)
        where TException : Exception
    {
        Assert.Null(factory.Outcome.ValidatedPrincipal);
        var failure = factory.Outcome.Failure;
        Assert.True(Causes(failure).OfType<TException>().Any(), $"Expected {typeof(TException).Name}, got: {failure}");
    }

    private static IEnumerable<Exception> Causes(Exception? failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Causes))
                {
                    yield return inner;
                }
            }
        }
    }

    private static async Task<bool> UserExistsAsync(OidcContractFactory factory, string email)
    {
        await using var db = factory.Database.CreateDbContext();
        var normalized = User.NormalizeEmail(email);
        return await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, Ct);
    }

    [GeneratedRegex("<form[^>]*\\saction=\"(?<action>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex FormAction();

    [GeneratedRegex("<input[^>]*\\sname=\"(?<name>[^\"]+)\"[^>]*\\svalue=\"(?<value>[^\"]*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex FormField();
}
