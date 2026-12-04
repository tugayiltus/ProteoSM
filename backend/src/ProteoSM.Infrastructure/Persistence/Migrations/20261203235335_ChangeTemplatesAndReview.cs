using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261203235335_ChangeTemplatesAndReview : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "result",
            table: "change_requests",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "template_id",
            table: "change_requests",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "template_revision",
            table: "change_requests",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "unplanned_events",
            table: "change_requests",
            type: "character varying(4000)",
            maxLength: 4000,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "change_follow_ups",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                change_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                task_id = table.Column<Guid>(type: "uuid", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_change_follow_ups", x => x.id);
                table.ForeignKey(
                    name: "fk_change_follow_ups_change_requests_change_id",
                    column: x => x.change_id,
                    principalTable: "change_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_change_follow_ups_work_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "work_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "change_templates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                owner_team_id = table.Column<Guid>(type: "uuid", nullable: true),
                risk = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                impact = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: true),
                implementation_plan = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                verification_plan = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                backout_plan = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_change_templates", x => x.id);
                table.CheckConstraint("ck_change_templates_impact", "impact IN ('high', 'medium', 'low')");
                table.CheckConstraint("ck_change_templates_risk", "risk IN ('high', 'medium', 'low')");
                table.ForeignKey(
                    name: "fk_change_templates_services_service_id",
                    column: x => x.service_id,
                    principalTable: "services",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_change_templates_teams_owner_team_id",
                    column: x => x.owner_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "change_template_tasks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                phase = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                template_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_change_template_tasks", x => x.id);
                table.CheckConstraint("ck_change_template_tasks_phase", "phase IN ('preparation', 'implementation', 'verification', 'backout')");
                table.ForeignKey(
                    name: "fk_change_template_tasks_change_templates_template_id",
                    column: x => x.template_id,
                    principalTable: "change_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_change_requests_template_id",
            table: "change_requests",
            column: "template_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_change_requests_result",
            table: "change_requests",
            sql: "result IN ('as_planned', 'with_deviations', 'not_achieved')");

        migrationBuilder.CreateIndex(
            name: "ix_change_follow_ups_task_id",
            table: "change_follow_ups",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ux_change_follow_ups_change_id_position",
            table: "change_follow_ups",
            columns: new[] { "change_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_change_template_tasks_template_id",
            table: "change_template_tasks",
            column: "template_id");

        migrationBuilder.CreateIndex(
            name: "ix_change_templates_owner_team_id",
            table: "change_templates",
            column: "owner_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_change_templates_service_id",
            table: "change_templates",
            column: "service_id");

        migrationBuilder.CreateIndex(
            name: "ux_change_templates_name",
            table: "change_templates",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_change_requests_change_templates_template_id",
            table: "change_requests",
            column: "template_id",
            principalTable: "change_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_change_requests_change_templates_template_id",
            table: "change_requests");

        migrationBuilder.DropTable(
            name: "change_follow_ups");

        migrationBuilder.DropTable(
            name: "change_template_tasks");

        migrationBuilder.DropTable(
            name: "change_templates");

        migrationBuilder.DropIndex(
            name: "ix_change_requests_template_id",
            table: "change_requests");

        migrationBuilder.DropCheckConstraint(
            name: "ck_change_requests_result",
            table: "change_requests");

        migrationBuilder.DropColumn(
            name: "result",
            table: "change_requests");

        migrationBuilder.DropColumn(
            name: "template_id",
            table: "change_requests");

        migrationBuilder.DropColumn(
            name: "template_revision",
            table: "change_requests");

        migrationBuilder.DropColumn(
            name: "unplanned_events",
            table: "change_requests");
    }
}
