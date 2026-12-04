using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ProteoSM.Application;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Operations;
using ProteoSM.Infrastructure;
using ProteoSM.Infrastructure.Email;
using ProteoSM.Infrastructure.Files;
using ProteoSM.Worker.Jobs;

namespace ProteoSM.Worker;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure();
        // AddApplication() registers audit/handler types that need ICurrentActor; ProteoSM.Api supplies HttpCurrentActor
        // for a request, the Worker has no signed-in user so it supplies its own system actor instead.
        builder.Services.AddScoped<ICurrentActor, WorkerCurrentActor>();
        builder.Services.AddOptions<WorkerOptions>()
            .BindConfiguration(WorkerOptions.SectionName)
            .Validate<IOptions<EmailOptions>>(
                (worker, email) => WorkerOptionsValidation.EmailSenderLeaseOutlastsSmtpTimeout(worker, email.Value),
                WorkerOptionsValidation.EmailSenderLeaseErrorMessage)
            .ValidateOnStart();
        builder.Services.AddOptions<AppOptions>()
            .BindConfiguration(AppOptions.SectionName)
            .Validate(o => AppOptionsValidation.IsValidPublicBaseUrl(o.PublicBaseUrl), AppOptionsValidation.PublicBaseUrlErrorMessage)
            .ValidateOnStart();
        // AddInfrastructure() already binds EmailOptions (so IEmailSender can resolve); this adds the Worker's own
        // fail-fast requirement (spec §3.5: "Email:Mode missing → worker refuses to start") on top of it.
        builder.Services.AddOptions<EmailOptions>()
            .Validate(o => o.Mode is EmailModes.Smtp or EmailModes.Pickup, $"Email:Mode must be '{EmailModes.Smtp}' or '{EmailModes.Pickup}'.")
            .ValidateOnStart();
        builder.Services.AddScoped<HeartbeatRecorder>();
        // NotifyBackupProblemsHandler reads the backup jobs' stale limits from the same section the API reads (ADR-0057).
        builder.Services.AddOptions<WorkerJobsOptions>().BindConfiguration(WorkerJobsOptions.SectionName);
        // Logs the file-store root the API must share (export files); fails startup when it is missing outside Development.
        builder.Services.AddHostedService<FileStoreRootLog>();

        builder.Services.AddHostedService<OutboxDispatcherJob>();
        builder.Services.AddHostedService<EmailSenderJob>();
        builder.Services.AddHostedService<SlaMonitorJob>();
        builder.Services.AddHostedService<CleanupJob>();
        builder.Services.AddHostedService<LicenceMonitorJob>();
        builder.Services.AddHostedService<BackupMonitorJob>();
        builder.Services.AddHostedService<ExportRunnerJob>();
        builder.Services.AddHostedService<InboundMailReaderJob>();

        var app = builder.Build();
        await app.RunAsync();
    }
}
