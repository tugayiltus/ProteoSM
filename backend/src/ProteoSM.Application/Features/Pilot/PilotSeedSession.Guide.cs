using ProteoSM.Application.Features.Catalog;
using ProteoSM.Application.Features.Changes;
using ProteoSM.Application.Features.Outages;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Pilot;

/// <summary>
/// Examples of the later modules, so a pilot shows them filled in: employee service options (ADR-0048), change
/// templates (ADR-0055) and one critical outage that is still going on (ADR-0054). Nothing here draws a random
/// number, so the counts and outcomes of the rest of the seed stay as they were.
/// </summary>
internal sealed partial class PilotSeedSession
{
    private const string OutageServiceName = "VPN";
    private const string OutageInternalNote = "VPN ağ geçidi yanıt vermiyor; sağlayıcıya kayıt açıldı.";
    private const string OutagePublicText = "Ofis dışından VPN bağlantısı şu an kurulamıyor. Ekibimiz çalışıyor.";
    private const string OutageUpdateText = "Sağlayıcı arızayı doğruladı; tahmini düzelme 1 saat.";
    private static readonly TimeSpan OutageAge = TimeSpan.FromHours(2);
    private static readonly TimeSpan OutageUpdateAge = TimeSpan.FromHours(1);

    private async Task SeedGuideExamplesAsync()
    {
        await SeedServiceOptionsAsync();
        await SeedChangeTemplatesAsync();
        await SeedOutageAsync();
    }

    private async Task SeedServiceOptionsAsync()
    {
        var sortOrder = 0;
        foreach (var option in PilotSeedServiceData.ServiceOptions)
        {
            var command = new CreateServiceOptionCommand(
                option.Title, option.Summary, _requestTypes[option.RequestType].Id, OptionalServiceId(option.Service), sortOrder++);
            await SetupAsync<CreateServiceOptionHandler, ServiceOptionItem>(_adminId, (h, ct) => h.HandleAsync(command, ct));
        }
    }

    private async Task SeedChangeTemplatesAsync()
    {
        foreach (var template in PilotSeedServiceData.ChangeTemplates)
        {
            var tasks = template.Tasks.Select(t => new ChangeTemplateTaskDraft(t.Phase, t.Title)).ToList();
            var draft = new ChangeTemplateDraft(
                template.Name, _intakeTeamId, template.Risk, template.Impact, OptionalServiceId(template.Service),
                template.ImplementationPlan, template.VerificationPlan, template.BackoutPlan, tasks);
            await SetupAsync<CreateChangeTemplateHandler, ChangeTemplateItem>(_adminId, (h, ct) => h.HandleAsync(new CreateChangeTemplateCommand(draft), ct));
        }
    }

    private async Task SeedOutageAsync()
    {
        var coordinator = _intakeMembers[0];
        var command = new DeclareOutageCommand(ServiceId(OutageServiceName), coordinator, LocationId: null, OutageInternalNote, OutagePublicText, TicketNumber: null);
        var outage = await ActAsync<DeclareOutageHandler, OutageDetail>(coordinator, realNow - OutageAge, (h, ct) => h.HandleAsync(command, ct));
        await ActAsync<AddOutageUpdateHandler, OutageDetail>(
            coordinator, realNow - OutageUpdateAge, (h, ct) => h.HandleAsync(new AddOutageUpdateCommand(outage.Id, OutageUpdateText), ct));
    }

    private Guid? OptionalServiceId(string? name) => name is null ? null : ServiceId(name);

    private Guid ServiceId(string name) =>
        _serviceIds[Array.FindIndex(PilotSeedServiceData.Services, s => s.Name == name)];
}
