using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261203092529_ServiceSlaTargets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_sla_targets_policy_version_id_ticket_kind_priority_request_",
            table: "sla_targets");

        migrationBuilder.AddColumn<bool>(
            name: "always_open",
            table: "sla_targets",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "service_id",
            table: "sla_targets",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "always_open",
            table: "sla_instances",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "target_rule",
            table: "sla_instances",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            defaultValue: "default");

        // Timers started before ADR-0050 ran on a request-type override when the policy version they started on holds
        // one for the ticket's request type, kind, current priority and metric (a priority change re-targets them).
        migrationBuilder.Sql("""
            UPDATE sla_instances i
            SET target_rule = 'request_type'
            FROM tickets t
            WHERE t.id = i.ticket_id
              AND t.request_type_id IS NOT NULL
              AND EXISTS (
                  SELECT 1 FROM sla_targets s
                  WHERE s.policy_version_id = i.policy_version_id
                    AND s.request_type_id = t.request_type_id
                    AND s.ticket_kind = t.kind
                    AND s.priority = t.priority
                    AND s.metric = i.metric);
            """);

        migrationBuilder.CreateIndex(
            name: "ix_sla_targets_policy_version_id_ticket_kind_priority_request_",
            table: "sla_targets",
            columns: new[] { "policy_version_id", "ticket_kind", "priority", "request_type_id", "service_id", "metric" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_sla_targets_service_id",
            table: "sla_targets",
            column: "service_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sla_targets_always_open",
            table: "sla_targets",
            sql: "NOT always_open OR service_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sla_targets_service_or_type",
            table: "sla_targets",
            sql: "service_id IS NULL OR request_type_id IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sla_instances_target_rule",
            table: "sla_instances",
            sql: "target_rule IN ('default', 'request_type', 'service')");

        migrationBuilder.AddForeignKey(
            name: "fk_sla_targets_services_service_id",
            table: "sla_targets",
            column: "service_id",
            principalTable: "services",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_sla_targets_services_service_id",
            table: "sla_targets");

        migrationBuilder.DropIndex(
            name: "ix_sla_targets_policy_version_id_ticket_kind_priority_request_",
            table: "sla_targets");

        migrationBuilder.DropIndex(
            name: "ix_sla_targets_service_id",
            table: "sla_targets");

        migrationBuilder.DropCheckConstraint(
            name: "ck_sla_targets_always_open",
            table: "sla_targets");

        migrationBuilder.DropCheckConstraint(
            name: "ck_sla_targets_service_or_type",
            table: "sla_targets");

        migrationBuilder.DropCheckConstraint(
            name: "ck_sla_instances_target_rule",
            table: "sla_instances");

        migrationBuilder.DropColumn(
            name: "always_open",
            table: "sla_targets");

        migrationBuilder.DropColumn(
            name: "service_id",
            table: "sla_targets");

        migrationBuilder.DropColumn(
            name: "always_open",
            table: "sla_instances");

        migrationBuilder.DropColumn(
            name: "target_rule",
            table: "sla_instances");

        migrationBuilder.CreateIndex(
            name: "ix_sla_targets_policy_version_id_ticket_kind_priority_request_",
            table: "sla_targets",
            columns: new[] { "policy_version_id", "ticket_kind", "priority", "request_type_id", "metric" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);
    }
}
