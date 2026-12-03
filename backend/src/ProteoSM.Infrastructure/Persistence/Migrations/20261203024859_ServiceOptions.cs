using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261203024859_ServiceOptions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "service_options",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                normalized_title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                summary = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                request_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_service_options", x => x.id);
                table.ForeignKey(
                    name: "fk_service_options_request_types_request_type_id",
                    column: x => x.request_type_id,
                    principalTable: "request_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_service_options_services_service_id",
                    column: x => x.service_id,
                    principalTable: "services",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_service_options_is_active_sort_order",
            table: "service_options",
            columns: new[] { "is_active", "sort_order" });

        migrationBuilder.CreateIndex(
            name: "ix_service_options_normalized_title",
            table: "service_options",
            column: "normalized_title",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_service_options_request_type_id",
            table: "service_options",
            column: "request_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_service_options_service_id",
            table: "service_options",
            column: "service_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "service_options");
    }
}
