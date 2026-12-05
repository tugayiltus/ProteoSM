using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205192802_StatusCheckConstraints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "ck_ticket_counters_kind",
            table: "ticket_counters",
            sql: "kind IN ('incident', 'request', 'change', 'problem', 'release', 'task')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_inbound_messages_status",
            table: "inbound_messages",
            sql: "status IN ('applied', 'review', 'dropped', 'attached', 'discarded')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_settings_method",
            table: "auth_settings",
            sql: "method IN ('local', 'entra', 'ldap')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_ticket_counters_kind",
            table: "ticket_counters");

        migrationBuilder.DropCheckConstraint(
            name: "ck_inbound_messages_status",
            table: "inbound_messages");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_settings_method",
            table: "auth_settings");
    }
}
