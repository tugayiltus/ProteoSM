using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205182340_SearchAndQueueIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_users_search_name",
            table: "users",
            column: "search_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_password_tokens_expires_at",
            table: "password_tokens",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_notification_outbox_open",
            table: "notification_outbox",
            column: "id",
            filter: "status = 'pending'");

        migrationBuilder.CreateIndex(
            name: "ix_export_jobs_open",
            table: "export_jobs",
            column: "id",
            filter: "status IN ('pending', 'running')");

        migrationBuilder.CreateIndex(
            name: "ix_email_deliveries_open",
            table: "email_deliveries",
            column: "id",
            filter: "status IN ('pending', 'sending')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_users_search_name",
            table: "users");

        migrationBuilder.DropIndex(
            name: "ix_password_tokens_expires_at",
            table: "password_tokens");

        migrationBuilder.DropIndex(
            name: "ix_notification_outbox_open",
            table: "notification_outbox");

        migrationBuilder.DropIndex(
            name: "ix_export_jobs_open",
            table: "export_jobs");

        migrationBuilder.DropIndex(
            name: "ix_email_deliveries_open",
            table: "email_deliveries");
    }
}
