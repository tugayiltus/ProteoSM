using Microsoft.AspNetCore.Http.HttpResults;
using ProteoSM.Api.Http;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Operations;

namespace ProteoSM.Api.Endpoints;

internal sealed record HealthResponse(string Status);

internal static class HealthEndpoints
{
    public static RouteGroupBuilder MapHealthEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet(ApiRoutes.Health, GetAsync).AllowAnonymous().WithTags("Health");
        return api;
    }

    /// <summary>Degraded when a Worker job is stale or the file scanner does not answer (ADR-0061).</summary>
    private static async Task<Ok<HealthResponse>> GetAsync(ListWorkerHeartbeatsHandler handler, IFileScanner scanner, CancellationToken cancellationToken)
    {
        var workers = (await handler.HandleAsync(cancellationToken)).Status;
        var status = workers == WorkerHealth.Ok && !await scanner.IsAvailableAsync(cancellationToken) ? WorkerHealth.Degraded : workers;
        return TypedResults.Ok(new HealthResponse(status));
    }
}
