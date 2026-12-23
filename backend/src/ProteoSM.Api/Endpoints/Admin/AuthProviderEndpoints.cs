using Microsoft.AspNetCore.Http.HttpResults;
using ProteoSM.Api.Contracts;
using ProteoSM.Api.Http;
using ProteoSM.Application.Features.Auth.Providers;

namespace ProteoSM.Api.Endpoints.Admin;

/// <summary>Administration of the login providers (ADR-0063); secrets go in and never come out.</summary>
internal static class AuthProviderEndpoints
{
    private const string Tag = "Admin: Auth providers";
    private const string IdRoute = "/{id:guid}";

    public static RouteGroupBuilder MapAuthProviderEndpoints(this RouteGroupBuilder admin)
    {
        var providers = admin.MapGroup(ApiRoutes.AuthProviders).WithTags(Tag);

        providers.MapGet("", async (ListAuthProvidersHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(ct)));
        providers.MapGet(IdRoute, async (Guid id, GetAuthProviderHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(id, ct)))
            .ProducesProblem(StatusCodes.Status404NotFound);
        providers.MapGet($"{IdRoute}/impact", async (Guid id, GetAuthProviderImpactHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(id, ct)))
            .ProducesProblem(StatusCodes.Status404NotFound);

        Write(providers.MapPost("/ldap", async (LdapProviderInput input, CreateAuthProviderHandler h, CancellationToken ct) => Created(await h.HandleAsync(input, ct))));
        Write(providers.MapPost("/entra", async (EntraProviderInput input, CreateAuthProviderHandler h, CancellationToken ct) => Created(await h.HandleAsync(input, ct))));
        Write(providers.MapPost("/oidc", async (OidcProviderInput input, CreateAuthProviderHandler h, CancellationToken ct) => Created(await h.HandleAsync(input, ct))));
        Write(providers.MapPut($"{IdRoute}/ldap", async (Guid id, UpdateAuthProviderRequest<LdapProviderInput> request, UpdateAuthProviderHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(ToCommand(id, request), ct))));
        Write(providers.MapPut($"{IdRoute}/entra", async (Guid id, UpdateAuthProviderRequest<EntraProviderInput> request, UpdateAuthProviderHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(ToCommand(id, request), ct))));
        Write(providers.MapPut($"{IdRoute}/oidc", async (Guid id, UpdateAuthProviderRequest<OidcProviderInput> request, UpdateAuthProviderHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(ToCommand(id, request), ct))));

        Write(providers.MapPut($"{IdRoute}/domains", async (Guid id, SetAuthProviderDomainsRequest request, SetAuthProviderDomainsHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new SetAuthProviderDomainsCommand(id, request.Version, request.Domains, request.AlternativesConfirmed, request.MoveDefaults), ct))));
        providers.MapPut("/order", async (OrderAuthProvidersCommand command, OrderAuthProvidersHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(command, ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest);
        Write(providers.MapPost($"{IdRoute}/test", async (Guid id, TestAuthProviderHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(id, ct))));
        Write(providers.MapPost($"{IdRoute}/enable", async (Guid id, VersionRequest request, SetAuthProviderEnabledHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new SetAuthProviderEnabledCommand(id, request.Version, IsEnabled: true), ct))));
        Write(providers.MapPost($"{IdRoute}/disable", async (Guid id, VersionRequest request, SetAuthProviderEnabledHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new SetAuthProviderEnabledCommand(id, request.Version, IsEnabled: false), ct))));
        Write(providers.MapDelete(IdRoute, async (Guid id, uint version, RemoveAuthProviderHandler h, CancellationToken ct) =>
        {
            await h.HandleAsync(new RemoveAuthProviderCommand(id, version), ct);
            return TypedResults.NoContent();
        }));

        return admin;
    }

    private static void Write(RouteHandlerBuilder endpoint) => endpoint
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

    private static Created<AuthProviderDto> Created(AuthProviderDto provider) =>
        TypedResults.Created($"{ApiRoutes.Admin}{ApiRoutes.AuthProviders}/{provider.Id}", provider);

    private static UpdateAuthProviderCommand<TInput> ToCommand<TInput>(Guid id, UpdateAuthProviderRequest<TInput> request)
        where TInput : class => new(id, request.Version, request.Settings);
}
