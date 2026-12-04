using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Features.Operations;
using ProteoSM.Application.Notifications;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Operations;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Operations;

/// <summary>The backup container reports into worker_heartbeats; a failed or stale backup mails the active admins once per run (ADR-0057).</summary>
[Collection(ApiCollection3.Name)]
public sealed class BackupAlertTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Instance = "backup";
    private const string Failure = "rclone: upload failed: 403 Forbidden";
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(2);
    private static readonly TimeSpan BeyondStaleLimit = TimeSpan.FromHours(31);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task SeedAsync(string job, TimeSpan age, string? error)
    {
        await using var db = factory.Database.CreateDbContext();
        db.WorkerHeartbeats.Add(WorkerHeartbeat.Create(job, Instance, DateTimeOffset.UtcNow - age, error));
        await db.SaveChangesAsync(Ct);
    }

    private async Task ReportAgainAsync(string job, string? error)
    {
        await using var db = factory.Database.CreateDbContext();
        var row = await db.WorkerHeartbeats.SingleAsync(h => h.Job == job, Ct);
        row.Record(DateTimeOffset.UtcNow, error);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<int> NotifyAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NotifyBackupProblemsHandler>().HandleAsync(Ct);
    }

    private async Task<int> AlertEventsAsync()
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.BackupFailed, Ct);
    }

    [Fact]
    public async Task A_healthy_backup_writes_no_alert()
    {
        await SeedAsync(BackupJobs.Archive, Fresh, error: null);
        await SeedAsync(BackupJobs.Offsite, Fresh, error: null);

        Assert.Equal(0, await NotifyAsync());
        Assert.Equal(0, await AlertEventsAsync());
    }

    [Fact]
    public async Task A_failed_run_is_announced_once_and_a_later_failed_run_again()
    {
        await SeedAsync(BackupJobs.Offsite, Fresh, Failure);

        await NotifyAsync();
        await NotifyAsync();
        Assert.Equal(1, await AlertEventsAsync());

        await ReportAgainAsync(BackupJobs.Offsite, Failure);
        await NotifyAsync();
        Assert.Equal(2, await AlertEventsAsync());

        await ReportAgainAsync(BackupJobs.Offsite, error: null);
        await NotifyAsync();
        Assert.Equal(2, await AlertEventsAsync());
    }

    [Fact]
    public async Task A_backup_that_stopped_reporting_is_announced_once()
    {
        await SeedAsync(BackupJobs.Archive, BeyondStaleLimit, error: null);

        await NotifyAsync();
        await NotifyAsync();

        Assert.Equal(1, await AlertEventsAsync());
    }

    [Fact]
    public async Task Other_worker_jobs_are_never_announced()
    {
        await SeedAsync("EmailSender", BeyondStaleLimit, "smtp down");

        Assert.Equal(0, await NotifyAsync());
    }

    [Fact]
    public async Task The_alert_mails_every_active_admin_with_the_job_error_and_system_page_link()
    {
        var admin = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "admin@example.com");
        var inactiveAdmin = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "old-admin@example.com");
        await ApiClient.LoginAsNewUserAsync(factory, UserRole.ItStaff, "tech@example.com");
        await using (var db = factory.Database.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == inactiveAdmin.User.Id, Ct);
            user.Deactivate(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        await SeedAsync(BackupJobs.Offsite, Fresh, Failure);
        await NotifyAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DispatchOutboxHandler>().HandleAsync(50, TimeSpan.FromMinutes(5), Ct);
        }

        await using var read = factory.Database.CreateDbContext();
        var mail = Assert.Single(await read.EmailDeliveries.Where(d => d.TemplateType == NotificationEventTypes.BackupFailed).ToListAsync(Ct));
        Assert.Equal(admin.User.Id, mail.RecipientUserId);
        Assert.Contains("Sunucu dışı kopya", mail.Subject + mail.Body, StringComparison.Ordinal);
        Assert.Contains(Failure, mail.Body, StringComparison.Ordinal);
        Assert.Contains("/admin/system", mail.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", mail.Body, StringComparison.Ordinal);
    }
}
