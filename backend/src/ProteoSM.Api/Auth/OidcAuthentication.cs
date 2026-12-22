using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ProteoSM.Api.Security;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;
using ProteoSM.Infrastructure.Identity;
using ProteoSM.Infrastructure.Net;
using ProteoSM.Infrastructure.Persistence;

namespace ProteoSM.Api.Auth;

/// <summary>
/// OpenID Connect sign-in with one independent scheme per provider in the database (ADR-0063): own callback, own state
/// protection and own cached options. The schemes themselves come from <see cref="ProviderSchemeProvider"/>.
/// </summary>
internal static partial class OidcAuthentication
{
    public const string ErrorRedirect = "/login?error=sso";
    private const string AfterSignIn = "/";

    /// <summary>Registers the handler without a fixed scheme, which is all <c>AddOpenIdConnect</c> would add on top.</summary>
    public static AuthenticationBuilder AddOidcProviders(this AuthenticationBuilder builder)
    {
        var services = builder.Services;
        services.AddSingleton<OidcOptionsVersions>();
        services.AddSingleton<IAuthenticationSchemeProvider, ProviderSchemeProvider>();
        services.AddSingleton<IConfigureOptions<OpenIdConnectOptions>, OidcOptionsSetup>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<OpenIdConnectOptions>, OpenIdConnectPostConfigureOptions>());
        services.AddTransient<OpenIdConnectHandler>();
        return builder;
    }

    /// <summary>Sends the browser to the provider; a provider that is off, unknown or unreachable leads back to the login page.</summary>
    public static async Task StartAsync(HttpContext context, Guid providerId, ILogger logger)
    {
        var scheme = OidcSchemes.NameFor(providerId);
        if (await context.RequestServices.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync(scheme) is null)
        {
            context.Response.Redirect(ErrorRedirect);
            return;
        }

        try
        {
            await context.ChallengeAsync(scheme, new AuthenticationProperties { RedirectUri = AfterSignIn });
        }
        catch (Exception e) when (!context.RequestAborted.IsCancellationRequested
            && e is InvalidOperationException or HttpRequestException or OpenIdConnectProtocolException or OperationCanceledException)
        {
            // The metadata of the provider could not be read or was refused.
            LogStartFailed(logger, e, providerId);
            context.Response.Redirect(ErrorRedirect);
        }
    }

    /// <summary>Replaces the provider's principal with the ProteoSM session principal, or ends at the login page with an error.</summary>
    internal static async Task OnTicketReceivedAsync(TicketReceivedContext context)
    {
        var handler = context.HttpContext.RequestServices.GetRequiredService<OidcSignInHandler>();
        if (!OidcSchemes.TryParseName(context.Scheme.Name, out var providerId))
        {
            throw new InvalidOperationException($"The scheme {context.Scheme.Name} belongs to no login provider.");
        }

        try
        {
            var session = await handler.HandleAsync(providerId, context.Principal!, context.HttpContext.RequestAborted);
            context.Principal = SessionClaims.CreatePrincipal(session);
            context.ReturnUri = AfterSignIn;
        }
        catch (AuthenticationFailedException)
        {
            context.Response.Redirect(ErrorRedirect);
            context.HandleResponse();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The sign-in through provider {ProviderId} could not start")]
    private static partial void LogStartFailed(ILogger logger, Exception exception, Guid providerId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The answer of login scheme {Scheme} was refused")]
    private static partial void LogRemoteFailure(ILogger logger, Exception? exception, string scheme);

    [LoggerMessage(Level = LogLevel.Error, Message = "The client secret of login provider {ProviderId} cannot be decrypted with the present keys; enter it again")]
    private static partial void LogSecretUnreadable(ILogger logger, Exception exception, Guid providerId);

    private sealed class OidcOptionsSetup(IServiceScopeFactory scopes, OidcBackchannel backchannel, OidcOptionsVersions versions, ILogger<OidcOptionsSetup> logger)
        : IConfigureNamedOptions<OpenIdConnectOptions>
    {
        public void Configure(OpenIdConnectOptions options) => Configure(Options.DefaultName, options);

        public void Configure(string? name, OpenIdConnectOptions options)
        {
            if (!OidcSchemes.TryParseName(name, out var providerId))
            {
                return;
            }

            using var scope = scopes.CreateScope();
            // Options are built synchronously by ASP.NET Core; this runs once per settings version, not per request.
            var provider = scope.ServiceProvider.GetRequiredService<AppDbContext>().AuthProviders.AsNoTracking().Include(p => p.Oidc).Single(p => p.Id == providerId);
            var settings = provider.Oidc ?? throw new InvalidOperationException($"Provider {providerId} has no OpenID Connect settings.");

            var secret = ReadSecret(settings, scope.ServiceProvider.GetRequiredService<IAuthSecretProtector>());
            var publicBaseUrl = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<AppOptions>>().CurrentValue.PublicBaseUrl;
            Apply(options, settings, secret);
            AddEvents(options, publicBaseUrl.TrimEnd('/') + options.CallbackPath, canRedeem: secret is not null);
            versions.Record(providerId, provider.ConfigVersion);
        }

        private void Apply(OpenIdConnectOptions options, OidcProviderSettings settings, string? secret)
        {
            options.Authority = OidcDiscovery.AuthorityOf(settings);
            options.MetadataAddress = OidcDiscovery.MetadataAddressOf(settings);
            options.Backchannel = settings.TenantId is null ? backchannel.Generic : backchannel.Entra;
            options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                options.MetadataAddress, new CheckedConfigurationRetriever(settings), new HttpDocumentRetriever(options.Backchannel) { RequireHttps = true });
            options.ClientId = settings.ClientId;
            options.ClientSecret = secret;
            options.CallbackPath = OidcSchemes.CallbackPathFor(settings);
            options.ResponseType = OpenIdConnectResponseType.Code;
            // Every standard provider can answer in the query; posting a form is an extension some do not have.
            options.ResponseMode = settings.TenantId is null ? OpenIdConnectResponseMode.Query : OpenIdConnectResponseMode.FormPost;
            options.UsePkce = true;
            options.MapInboundClaims = false;
            options.SaveTokens = false;
            options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            // The handler drops the issuer by default, but an account is the subject inside its issuer.
            options.ClaimActions.Remove(OidcIdentityMapper.IssuerClaim);
            options.Scope.Clear();
            foreach (var scopeName in settings.Scopes)
            {
                options.Scope.Add(scopeName);
            }
        }

        private void AddEvents(OpenIdConnectOptions options, string redirectUri, bool canRedeem)
        {
            options.Events.OnRedirectToIdentityProvider = context =>
            {
                if (!canRedeem)
                {
                    context.Response.Redirect(ErrorRedirect);
                    context.HandleResponse();
                    return Task.CompletedTask;
                }

                // The registered redirect URI is the company address, not whatever host the request came through. The
                // handler stores this value after the event and sends it again when it redeems the code.
                context.ProtocolMessage.RedirectUri = redirectUri;
                return Task.CompletedTask;
            };
            options.Events.OnTicketReceived = OnTicketReceivedAsync;
            options.Events.OnRemoteFailure = context =>
            {
                LogRemoteFailure(logger, context.Failure, context.Scheme.Name);
                context.Response.Redirect(ErrorRedirect);
                context.HandleResponse();
                return Task.CompletedTask;
            };
        }

        /// <summary>Null when the stored secret is missing or was encrypted with lost keys: only this provider stops working.</summary>
        private string? ReadSecret(OidcProviderSettings settings, IAuthSecretProtector secrets)
        {
            try
            {
                return settings.ClientSecretProtected is { } stored ? secrets.Unprotect(stored) : null;
            }
            catch (CryptographicException e)
            {
                LogSecretUnreadable(logger, e, settings.ProviderId);
                return null;
            }
        }
    }

    /// <summary>Refuses metadata of a provider an admin typed in when it speaks for another issuer or sends the browser away from HTTPS.</summary>
    private sealed class CheckedConfigurationRetriever(OidcProviderSettings settings) : IConfigurationRetriever<OpenIdConnectConfiguration>
    {
        public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(string address, IDocumentRetriever retriever, CancellationToken cancel)
        {
            var configuration = await OpenIdConnectConfigurationRetriever.GetAsync(address, retriever, cancel);
            if (settings.TenantId is null
                && (!OidcDiscovery.IssuerMatches(settings, configuration.Issuer) || !OidcDiscovery.IsHttps(configuration.AuthorizationEndpoint)))
            {
                throw new InvalidOperationException($"The metadata at {address} does not belong to {settings.Authority} or names an authorization address without HTTPS.");
            }

            return configuration;
        }
    }
}
