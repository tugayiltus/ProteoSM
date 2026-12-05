using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Catalog;
using ProteoSM.Application.Features.Changes;
using ProteoSM.Application.Features.Email.Inbound;
using ProteoSM.Application.Features.Outages;
using ProteoSM.Application.Features.Settings;
using ProteoSM.Application.Features.Sla.Admin;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Email;
using ProteoSM.Domain.Sla;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Pilot;

/// <summary>
/// Examples of the later modules, so a pilot shows them filled in: employee service options (ADR-0048), change
/// templates (ADR-0055), one critical outage that is still going on (ADR-0054), service SLA targets (ADR-0050), the
/// SLA escalation contact (ADR-0051) and mail in the inbound review queue (ADR-0056). Nothing here draws a random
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

    // A service with a tighter, 7/24 resolution target than the default (ADR-0050).
    private const string ServiceSlaName = "VPN";
    private static readonly (Priority Priority, int Minutes)[] ServiceSlaResolution = [(Priority.P1, 120), (Priority.P2, 240)];
    private const int ServiceSlaWarningPercent = 75;

    // Mail that waits in the review queue (ADR-0056): one from an unknown address, one from an employee without a ticket.
    private const string UnknownSenderAddress = "tedarikci@ornek-firma.example.com";
    private const string UnknownSenderName = "Örnek Firma Destek";
    private const string UnknownSenderSubject = "Yazıcı bakım teklifi";
    private const string UnknownSenderBody = "Merhaba, yıllık yazıcı bakım teklifimizi ekte bulabilirsiniz.";
    private const string NoTicketSubject = "Ekran kartı arızası";
    private const string NoTicketBody = "Merhaba, bilgisayarımın ekranı ara ara kararıyor. Yardımcı olabilir misiniz?";
    private const string GuideMailIdDomain = "guide.pilot.example.com";
    private const uint GuideMailUidValidity = 1;
    private static readonly TimeSpan GuideMailAge = TimeSpan.FromMinutes(40);

    private async Task SeedGuideExamplesAsync()
    {
        await SeedServiceOptionsAsync();
        await SeedChangeTemplatesAsync();
        await SeedOutageAsync();
        await SeedServiceSlaAsync();
        await SeedEscalationContactAsync();
        await SeedReviewMailAsync();
    }

    private async Task SeedServiceSlaAsync()
    {
        var policy = await SetupAsync<GetPolicyHandler, PolicyDetail>(_adminId, (h, ct) => h.HandleAsync(ct));
        var serviceId = ServiceId(ServiceSlaName);
        var targets = policy.Targets
            .Concat(ServiceSlaResolution.Select(t => new PolicyTargetItem(
                TicketKind.Incident, t.Priority, null, SlaMetric.Resolution, t.Minutes, ServiceSlaWarningPercent, serviceId, AlwaysOpen: true)))
            .ToList();
        await SetupAsync<CreatePolicyVersionHandler, PolicyDetail>(_adminId, (h, ct) => h.HandleAsync(new CreatePolicyVersionCommand(targets, policy.PauseRules), ct));
    }

    private async Task SeedEscalationContactAsync()
    {
        var settings = await SetupAsync<GetSystemSettingsHandler, SystemSettingsDto>(_adminId, (h, ct) => h.HandleAsync(ct));
        var command = new UpdateSystemSettingsCommand(settings.LicenceNoticeDays, settings.WarrantyWindowDays, settings.Version, _intakeMembers[0]);
        await SetupAsync<UpdateSystemSettingsHandler, SystemSettingsDto>(_adminId, (h, ct) => h.HandleAsync(command, ct));
    }

    private async Task SeedReviewMailAsync()
    {
        var employeeAddress = Email($"{PilotSeedData.EmployeeEmailPrefix}{1:D2}");
        (string From, string? Name, string Subject, string Body)[] mails =
        [
            (UnknownSenderAddress, UnknownSenderName, UnknownSenderSubject, UnknownSenderBody),
            (employeeAddress, null, NoTicketSubject, NoTicketBody),
        ];
        var at = realNow - GuideMailAge;
        for (var index = 0; index < mails.Length; index++)
        {
            var (from, name, subject, body) = mails[index];
            var uid = (uint)index + 1;
            var mail = new InboundMail(
                $"<{uid}@{GuideMailIdDomain}>", GuideMailUidValidity, uid, from, name, subject, at, new Dictionary<string, string>(),
                body, null, AttachmentCount: 0, IsTooLarge: false, InReplyTo: null, References: null);
            await ActAsync<ProcessInboundMailHandler, InboundMessageStatus?>(null, at, (h, ct) => h.HandleAsync(mail, ct));
        }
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
