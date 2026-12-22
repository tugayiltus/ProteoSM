using ProteoSM.Application.Features.Auth.Settings;
using ProteoSM.Domain.Auth;
using ProteoSM.Application.Abstractions;
using ProteoSM.Api.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using ProteoSM.Api.Contracts;
using ProteoSM.Api.Http;
using ProteoSM.Api.Security;
using ProteoSM.Application.Features.Auth;
using ProteoSM.Application.Features.Auth.Directory;

namespace ProteoSM.Api.Endpoints;

internal static class AuthEndpoints
{
    private const string Tag = "Auth";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup(ApiRoutes.Auth).WithTags(Tag);

        auth.MapGet("/csrf", GetCsrfToken).AllowAnonymous();
        auth.MapGet("/method", async (GetLoginMethodHandler handler, CancellationToken ct) => TypedResults.Ok(await handler.HandleAsync(ct))).AllowAnonymous();
        auth.MapGet("/oidc/start", StartEntraAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Login);
        auth.MapGet("/oidc/{providerId:guid}/start", StartOidcAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Login)
            .Produces(StatusCodes.Status302Found);
        // The handler of an enabled provider answers its callback before routing gets here; what arrives is off or unknown.
        foreach (var callback in (string[])["/oidc/callback", "/oidc/{providerId:guid}/callback"])
        {
            auth.MapMethods(callback, [HttpMethods.Get, HttpMethods.Post], () => TypedResults.Redirect(OidcAuthentication.ErrorRedirect))
                .AllowAnonymous().WithMetadata(new SkipCsrfMetadata()).ExcludeFromDescription();
        }

        auth.MapPost("/login/ldap", LdapLoginAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Login)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        auth.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Login)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/logout", (Delegate)LogoutAsync).RequireAuthorization(Policies.PasswordChangePending);
        auth.MapGet("/me", GetMeAsync).RequireAuthorization(Policies.PasswordChangePending)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/forgot-password", ForgotPasswordAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.ForgotPassword)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/set-password", SetPasswordAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.SetPassword)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization(Policies.PasswordChangePending).RequireRateLimiting(RateLimitPolicies.Login)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status429TooManyRequests);

        return api;
    }

    private static Ok<CsrfTokenResponse> GetCsrfToken(HttpContext context, IAntiforgery antiforgery) =>
        TypedResults.Ok(new CsrfTokenResponse(antiforgery.GetAndStoreTokens(context).RequestToken!));

    private static async Task<Ok<LoginResponse>> LoginAsync(LoginRequest request, LoginHandler handler, HttpContext context, CancellationToken cancellationToken)
    {
        var session = await handler.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, SessionClaims.CreatePrincipal(session));
        return TypedResults.Ok(new LoginResponse(session.MustChangePassword));
    }

    /// <summary>"Microsoft ile giriş yap": a full-page navigation that redirects to Microsoft; 404 unless Entra is the method.</summary>
    private static async Task<IResult> StartEntraAsync(IAppDbContext db, HttpContext context, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var settings = await db.AuthSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (settings.Method != LoginMethod.Entra)
        {
            return Results.NotFound();
        }

        // The login page does not choose a provider yet: the first enabled one, while Entra is the login method.
        var providerId = await db.AuthProviders.Where(p => p.Type == AuthProviderType.Entra && p.IsEnabled).OrderBy(p => p.DisplayOrder).Select(p => p.Id).FirstOrDefaultAsync(cancellationToken);
        await StartOidcAsync(providerId, context, loggers);
        return Results.Empty;
    }

    /// <summary>A full-page navigation that redirects to the login provider, or back to the login page when it cannot start.</summary>
    private static Task StartOidcAsync(Guid providerId, HttpContext context, ILoggerFactory loggers) =>
        OidcAuthentication.StartAsync(context, providerId, loggers.CreateLogger(typeof(OidcAuthentication)));

    private static async Task<Ok<LoginResponse>> LdapLoginAsync(LdapLoginRequest request, IAppDbContext db, LdapLoginHandler handler, HttpContext context, CancellationToken cancellationToken)
    {
        // The login page does not choose a provider yet: the first enabled one, while LDAP is the login method.
        var providerId = await db.AuthSettings.AnyAsync(s => s.Method == LoginMethod.Ldap, cancellationToken)
            ? await db.AuthProviders.Where(p => p.Type == AuthProviderType.Ldap && p.IsEnabled).OrderBy(p => p.DisplayOrder).Select(p => p.Id).FirstOrDefaultAsync(cancellationToken)
            : Guid.Empty;
        var session = await handler.HandleAsync(new LdapLoginCommand(providerId, request.Identifier, request.Password), cancellationToken);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, SessionClaims.CreatePrincipal(session));
        return TypedResults.Ok(new LoginResponse(session.MustChangePassword));
    }

    private static async Task<NoContent> LogoutAsync(HttpContext context)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<MeDto>> GetMeAsync(GetMeHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(cancellationToken));

    /// <summary>Always 202 with no body, whether or not the email names an active account (spec §4: no enumeration).</summary>
    private static async Task<Accepted> ForgotPasswordAsync(ForgotPasswordRequest request, ForgotPasswordHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ForgotPasswordCommand(request.Email), cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    /// <summary>Does not sign in: the user logs in with the new password afterwards.</summary>
    private static async Task<NoContent> SetPasswordAsync(SetPasswordRequest request, SetPasswordHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetPasswordCommand(request.Token, request.NewPassword), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Re-issues the cookie with the new security stamp so this session survives the rotation.</summary>
    private static async Task<NoContent> ChangePasswordAsync(
        ChangePasswordCommand command, ChangePasswordHandler handler, HttpContext context, CancellationToken cancellationToken)
    {
        var session = await handler.HandleAsync(command, cancellationToken);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, SessionClaims.CreatePrincipal(session));
        return TypedResults.NoContent();
    }
}
