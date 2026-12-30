using ProteoSM.Api.Auth;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ProteoSM.Api.Http;
using ProteoSM.Api.OpenApi;
using ProteoSM.Api.Security;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Operations;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api;

internal static class ApiServiceCollectionExtensions
{
    private const string SessionCookieName = "__Host-proteosm";
    private const string AntiforgeryCookieName = "__Host-proteosm-af";
    private const string ApiTitle = "ProteoSM API";
    private const string UnknownClient = "unknown";
    private static readonly TimeSpan RateLimitWindow = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName))
            .Validate(o => o.LoginPermitLimitPerMinute > 0 && o.ForgotPasswordPermitLimitPerMinute > 0 && o.SetPasswordPermitLimitPerMinute > 0 && o.MonitoringPermitLimitPerMinute > 0 && o.SessionHours > 0 && o.MaxSessionHours >= o.SessionHours, "Security limits must be positive, and MaxSessionHours at least SessionHours.")
            .ValidateOnStart();
        services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName))
            .Validate(o => AppOptionsValidation.IsValidPublicBaseUrl(o.PublicBaseUrl), AppOptionsValidation.PublicBaseUrlErrorMessage)
            .ValidateOnStart();

        services.AddOptions<ProxyTrustOptions>()
            .Bind(configuration.GetSection(ProxyTrustOptions.SectionName))
            .Validate(o =>
            {
                // Throws with the invalid value, which the host reports at startup.
                ProxyTrust.CreateForwardedHeadersOptions(o);
                return true;
            })
            .ValidateOnStart();

        services.AddOptions<WorkerJobsOptions>().Bind(configuration.GetSection(WorkerJobsOptions.SectionName));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, HttpCurrentActor>();

        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));

            // Numbers stay numbers in the contract (no quoted numbers), so generated TS types are plain `number`.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer<OmittedWhenNullSchemaTransformer>();
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = ApiTitle;
                return Task.CompletedTask;
            });
        });

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = SessionCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.SlidingExpiration = true;
                options.Events.OnSigningIn = SessionLifetime.StampAsync;
                options.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
                options.Events.OnRedirectToLogin = context => ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthenticated);
                options.Events.OnRedirectToAccessDenied = context => ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden);
            })
            .AddOidcProviders();
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<IOptions<SecurityOptions>>((cookie, security) => cookie.ExpireTimeSpan = TimeSpan.FromHours(security.Value.SessionHours));

        var passwordChanged = new PasswordChangedRequirement();
        var signedInWithChangedPassword = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(passwordChanged).Build();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(signedInWithChangedPassword)
            // A bare RequireAuthorization() must not skip the pending-password gate.
            .SetDefaultPolicy(signedInWithChangedPassword)
            .AddPolicy(Policies.PasswordChangePending, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(Policies.ItStaffOrAdmin, policy => policy.RequireAuthenticatedUser().AddRequirements(passwordChanged).RequireRole(UserRoleNames.ItStaff, UserRoleNames.Admin))
            .AddPolicy(Policies.Admin, policy => policy.RequireAuthenticatedUser().AddRequirements(passwordChanged).RequireRole(UserRoleNames.Admin));
        services.AddSingleton<IAuthorizationHandler, PasswordChangedHandler>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, ApiAuthorizationResultHandler>();

        services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfValidationMiddleware.HeaderName;
            options.Cookie.Name = AntiforgeryCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => new ValueTask(
                ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited));
            options.AddPolicy(RateLimitPolicies.Login, context =>
                PerClientPerMinute(context, context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.LoginPermitLimitPerMinute));
            // One request per sign-in, counted on its own so that it does not halve the login limit.
            options.AddPolicy(RateLimitPolicies.SignInRoute, context =>
                PerClientPerMinute(context, context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.LoginPermitLimitPerMinute));
            options.AddPolicy(RateLimitPolicies.ForgotPassword, context =>
                PerClientPerMinute(context, context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.ForgotPasswordPermitLimitPerMinute));
            options.AddPolicy(RateLimitPolicies.SetPassword, context =>
                PerClientPerMinute(context, context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.SetPasswordPermitLimitPerMinute));
            options.AddPolicy(RateLimitPolicies.Monitoring, context =>
                PerClientPerMinute(context, context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.MonitoringPermitLimitPerMinute));
        });

        return services;
    }

    private static RateLimitPartition<string> PerClientPerMinute(HttpContext context, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? UnknownClient,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = RateLimitWindow, QueueLimit = 0 });
}
