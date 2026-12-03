using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261203232747_Outages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events");

        migrationBuilder.CreateTable(
            name: "outages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                coordinator_id = table.Column<Guid>(type: "uuid", nullable: false),
                location_id = table.Column<Guid>(type: "uuid", nullable: true),
                internal_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                public_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                declared_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outages", x => x.id);
                table.CheckConstraint("ck_outages_status", "status IN ('active', 'resolved')");
                table.ForeignKey(
                    name: "fk_outages_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outages_services_service_id",
                    column: x => x.service_id,
                    principalTable: "services",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outages_users_coordinator_id",
                    column: x => x.coordinator_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outages_users_declared_by_id",
                    column: x => x.declared_by_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outage_tickets",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outage_tickets", x => x.id);
                table.ForeignKey(
                    name: "fk_outage_tickets_outages_outage_id",
                    column: x => x.outage_id,
                    principalTable: "outages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outage_tickets_tickets_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "tickets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outage_tickets_users_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outage_updates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outage_updates", x => x.id);
                table.ForeignKey(
                    name: "fk_outage_updates_outages_outage_id",
                    column: x => x.outage_id,
                    principalTable: "outages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_outage_updates_users_author_id",
                    column: x => x.author_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events",
            sql: "kind IN ('created', 'assigned', 'transferred', 'status_changed', 'public_comment', 'internal_note', 'priority_changed', 'approval_requested', 'approval_decided', 'approval_voided', 'approval_reassigned', 'related_request_created', 'asset_linked', 'asset_unlinked', 'completed', 'cancelled', 'change_linked', 'change_unlinked', 'problem_linked', 'problem_unlinked', 'service_set', 'service_cleared', 'rating_given', 'routed', 'sla_escalated', 'outage_linked', 'outage_unlinked')");

        migrationBuilder.CreateIndex(
            name: "ix_outage_tickets_created_by_id",
            table: "outage_tickets",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_outage_tickets_outage_id",
            table: "outage_tickets",
            column: "outage_id");

        migrationBuilder.CreateIndex(
            name: "ux_outage_tickets_ticket_id",
            table: "outage_tickets",
            column: "ticket_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outage_updates_author_id",
            table: "outage_updates",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_outage_updates_outage_id_created_at",
            table: "outage_updates",
            columns: new[] { "outage_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_outages_coordinator_id",
            table: "outages",
            column: "coordinator_id");

        migrationBuilder.CreateIndex(
            name: "ix_outages_declared_by_id",
            table: "outages",
            column: "declared_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_outages_location_id",
            table: "outages",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_outages_service_id",
            table: "outages",
            column: "service_id");

        migrationBuilder.CreateIndex(
            name: "ix_outages_service_id1",
            table: "outages",
            column: "service_id",
            unique: true,
            filter: "status = 'active'");

        migrationBuilder.CreateIndex(
            name: "ix_outages_status_started_at",
            table: "outages",
            columns: new[] { "status", "started_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "outage_tickets");

        migrationBuilder.DropTable(
            name: "outage_updates");

        migrationBuilder.DropTable(
            name: "outages");

        migrationBuilder.DropCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events");

        migrationBuilder.AddCheckConstraint(
            name: "ck_ticket_events_kind",
            table: "ticket_events",
            sql: "kind IN ('created', 'assigned', 'transferred', 'status_changed', 'public_comment', 'internal_note', 'priority_changed', 'approval_requested', 'approval_decided', 'approval_voided', 'approval_reassigned', 'related_request_created', 'asset_linked', 'asset_unlinked', 'completed', 'cancelled', 'change_linked', 'change_unlinked', 'problem_linked', 'problem_unlinked', 'service_set', 'service_cleared', 'rating_given', 'routed', 'sla_escalated')");
    }
}
