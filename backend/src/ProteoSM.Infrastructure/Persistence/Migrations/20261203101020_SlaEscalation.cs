using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261203101020_SlaEscalation : Migration
{
    private static readonly Guid TemplateId = new("c3e8a51d-6b2f-4d97-8a10-5e4f9b72d6c8");
    private static readonly Guid SystemSeedActor = Guid.Empty;
    private static readonly DateTimeOffset SeedTimestamp = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events");

        migrationBuilder.AddColumn<Guid>(
            name: "escalation_user_id",
            table: "teams",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "escalation_user_id",
            table: "system_settings",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "skip_reason",
            table: "notification_outbox",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events",
            sql: "kind IN ('created', 'assigned', 'transferred', 'status_changed', 'public_comment', 'internal_note', 'priority_changed', 'approval_requested', 'approval_decided', 'approval_voided', 'approval_reassigned', 'related_request_created', 'asset_linked', 'asset_unlinked', 'completed', 'cancelled', 'change_linked', 'change_unlinked', 'problem_linked', 'problem_unlinked', 'service_set', 'service_cleared', 'rating_given', 'routed', 'sla_escalated')");

        migrationBuilder.CreateIndex(
            name: "ix_teams_escalation_user_id",
            table: "teams",
            column: "escalation_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_system_settings_escalation_user_id",
            table: "system_settings",
            column: "escalation_user_id");

        migrationBuilder.AddForeignKey(
            name: "fk_system_settings_users_escalation_user_id",
            table: "system_settings",
            column: "escalation_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_teams_users_escalation_user_id",
            table: "teams",
            column: "escalation_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.InsertData(
            table: "email_templates",
            columns: new[] { "id", "event_type", "subject", "body", "updated_by", "updated_at" },
            values: new object[]
            {
                TemplateId,
                "sla_escalated",
                "[{{ticketNumber}}] SLA ihlali eskalasyonu",
                "Sayın {{recipientName}},\n\n{{subject}} konulu kaydın {{slaMetric}} hedefi aşıldı ve size eskale edildi.\nHedef zaman: {{dueAt}}\nDurum: {{status}}\n\nKaydı görüntülemek için: {{ticketUrl}}\n\nProteoSM by ProteONE",
                SystemSeedActor,
                SeedTimestamp,
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(table: "email_templates", keyColumn: "id", keyValue: TemplateId);

        migrationBuilder.DropForeignKey(
            name: "fk_system_settings_users_escalation_user_id",
            table: "system_settings");

        migrationBuilder.DropForeignKey(
            name: "fk_teams_users_escalation_user_id",
            table: "teams");

        migrationBuilder.DropCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events");

        migrationBuilder.DropIndex(
            name: "ix_teams_escalation_user_id",
            table: "teams");

        migrationBuilder.DropIndex(
            name: "ix_system_settings_escalation_user_id",
            table: "system_settings");

        migrationBuilder.DropColumn(
            name: "escalation_user_id",
            table: "teams");

        migrationBuilder.DropColumn(
            name: "escalation_user_id",
            table: "system_settings");

        migrationBuilder.DropColumn(
            name: "skip_reason",
            table: "notification_outbox");

        migrationBuilder.AddCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events",
            sql: "kind IN ('created', 'assigned', 'transferred', 'status_changed', 'public_comment', 'internal_note', 'priority_changed', 'approval_requested', 'approval_decided', 'approval_voided', 'approval_reassigned', 'related_request_created', 'asset_linked', 'asset_unlinked', 'completed', 'cancelled', 'change_linked', 'change_unlinked', 'problem_linked', 'problem_unlinked', 'service_set', 'service_cleared', 'rating_given', 'routed')");
    }
}
