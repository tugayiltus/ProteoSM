using Microsoft.AspNetCore.Http.HttpResults;
using ProteoSM.Api.Contracts;
using ProteoSM.Api.Http;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Email.Inbound;
using ProteoSM.Domain.Email;

namespace ProteoSM.Api.Endpoints.Admin;

/// <summary>A null or empty password keeps the stored one.</summary>
public sealed record UpdateInboundMailSettingsRequest(string Host, int Port, EmailSecurity Security, string UserName, string? Password, string? Folder, uint Version);

/// <summary>The shared mailbox the reader takes replies from (ADR-0056); admin only through the admin group.</summary>
internal static class InboundMailSettingsEndpoints
{
    private const string Tag = "Admin: Inbound mail";

    public static RouteGroupBuilder MapInboundMailSettingsEndpoints(this RouteGroupBuilder admin)
    {
        var settings = admin.MapGroup(ApiRoutes.InboundMailSettings).WithTags(Tag);
        settings.MapGet("", async (GetInboundMailSettingsHandler handler, CancellationToken ct) => TypedResults.Ok(await handler.HandleAsync(ct)));
        settings.MapPut("", async Task<Ok<InboundMailSettingsDto>> (UpdateInboundMailSettingsRequest r, UpdateInboundMailSettingsHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.HandleAsync(new UpdateInboundMailSettingsCommand(r.Host, r.Port, r.Security, r.UserName, r.Password, r.Folder, r.Version), ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict);
        settings.MapPost("/test", async Task<Ok<EmailTestResult>> (TestInboundMailSettingsHandler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.HandleAsync(ct)));
        settings.MapPost("/enable", async Task<Ok<InboundMailSettingsDto>> (VersionRequest r, SwitchInboundMailHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.EnableAsync(new SwitchInboundMailCommand(r.Version), ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict);
        settings.MapPost("/disable", async Task<Ok<InboundMailSettingsDto>> (VersionRequest r, SwitchInboundMailHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.DisableAsync(new SwitchInboundMailCommand(r.Version), ct)))
            .ProducesProblem(StatusCodes.Status409Conflict);
        return admin;
    }
}
