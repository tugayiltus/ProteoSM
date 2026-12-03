using ProteoSM.Api.Http;
using ProteoSM.Application.Features.Settings;

namespace ProteoSM.Api.Endpoints.Admin;

/// <summary>Replaces every setting; a null <paramref name="EscalationUserId"/> removes the global escalation contact.</summary>
public sealed record UpdateSystemSettingsRequest(int LicenceNoticeDays, int WarrantyWindowDays, uint Version, Guid? EscalationUserId = null);

/// <summary>Company-wide settings (ADR-0042); the admin group checks the role.</summary>
internal static class SystemSettingsEndpoints
{
    private const string Tag = "Admin: Settings";

    public static RouteGroupBuilder MapSystemSettingsEndpoints(this RouteGroupBuilder admin)
    {
        var settings = admin.MapGroup(ApiRoutes.SystemSettings).WithTags(Tag);
        settings.MapGet("", async (GetSystemSettingsHandler h, CancellationToken ct) => TypedResults.Ok(await h.HandleAsync(ct)));
        settings.MapPut("", async (UpdateSystemSettingsRequest r, UpdateSystemSettingsHandler h, CancellationToken ct) =>
                TypedResults.Ok(await h.HandleAsync(new UpdateSystemSettingsCommand(r.LicenceNoticeDays, r.WarrantyWindowDays, r.Version, r.EscalationUserId), ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict);
        return admin;
    }
}
