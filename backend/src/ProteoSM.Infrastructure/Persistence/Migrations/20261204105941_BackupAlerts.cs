using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261204105941_BackupAlerts : Migration
{
    private static readonly Guid TemplateId = new("0c7e4f1a-2b9d-4e63-8a51-6d2f9b3c7e18");
    private static readonly Guid SystemSeedActor = Guid.Empty;
    private static readonly DateTimeOffset SeedTimestamp = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] TemplateColumns = ["id", "event_type", "subject", "body", "updated_by", "updated_at"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "alerted_run_at",
            table: "worker_heartbeats",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.InsertData(
            table: "email_templates",
            columns: TemplateColumns,
            values: new object[]
            {
                TemplateId,
                "backup_failed",
                "Yedekleme sorunu: {{backupJob}}",
                "Sayın {{recipientName}},\n\n{{backupJob}} başarısız oldu veya zamanında çalışmadı.\nSon çalışma: {{lastRunAt}}\nHata: {{errorText}}\n\nAyrıntılar için: {{systemUrl}}\n\nProteoSM by ProteONE",
                SystemSeedActor,
                SeedTimestamp,
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM email_deliveries WHERE template_type = 'backup_failed'; DELETE FROM notification_outbox WHERE event_type = 'backup_failed';");
        migrationBuilder.DeleteData(table: "email_templates", keyColumn: "id", keyValue: TemplateId);

        migrationBuilder.DropColumn(
            name: "alerted_run_at",
            table: "worker_heartbeats");
    }
}
