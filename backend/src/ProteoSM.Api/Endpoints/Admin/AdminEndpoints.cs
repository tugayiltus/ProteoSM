using ProteoSM.Api.Endpoints.Changes;
using ProteoSM.Api.Http;
using ProteoSM.Api.Security;

namespace ProteoSM.Api.Endpoints.Admin;

internal static class AdminEndpoints
{
    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup(ApiRoutes.AdminGroup).RequireAuthorization(Policies.Admin);
        admin.MapUserEndpoints();
        admin.MapDepartmentEndpoints();
        admin.MapLocationEndpoints();
        admin.MapTeamEndpoints();
        admin.MapServiceAdminEndpoints();
        admin.MapMonitoringSourceEndpoints();
        admin.MapSystemSettingsEndpoints();
        admin.MapAnnouncementAdminEndpoints();
        admin.MapChangeTemplateAdminEndpoints();
        admin.MapCatalogEndpoints();
        admin.MapAuditEndpoints();
        admin.MapEmailTemplateEndpoints();
        admin.MapEmailDeliveryEndpoints();
        admin.MapSlaEndpoints();
        admin.MapAuthSettingsEndpoints();
        admin.MapAuthProviderEndpoints();
        admin.MapEmailSettingsEndpoints();
        admin.MapInboundMailSettingsEndpoints();
        admin.MapSystemEndpoints();
        return admin;
    }
}
