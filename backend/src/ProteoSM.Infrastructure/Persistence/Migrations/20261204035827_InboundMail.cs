using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261204035827_InboundMail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "inbound_mail_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                port = table.Column<int>(type: "integer", nullable: false),
                security = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                user_name = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                password_protected = table.Column<string>(type: "text", nullable: true),
                folder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                tested_fingerprint = table.Column<string>(type: "text", nullable: true),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                last_tested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_test_succeeded = table.Column<bool>(type: "boolean", nullable: true),
                last_test_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbound_mail_settings", x => x.id);
                table.CheckConstraint("ck_inbound_mail_settings_port", "port BETWEEN 1 AND 65535");
                table.CheckConstraint("ck_inbound_mail_settings_security", "security <> 'none'");
            });

        migrationBuilder.CreateTable(
            name: "inbound_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                from_address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                from_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                original_text = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: true),
                attachment_count = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                sender_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                comment_id = table.Column<Guid>(type: "uuid", nullable: true),
                handled_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                handled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                discard_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbound_messages", x => x.id);
                table.ForeignKey(
                    name: "fk_inbound_messages_ticket_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "ticket_comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inbound_messages_tickets_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "tickets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inbound_messages_users_handled_by_id",
                    column: x => x.handled_by_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inbound_messages_users_sender_user_id",
                    column: x => x.sender_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_comment_id",
            table: "inbound_messages",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_handled_by_id",
            table: "inbound_messages",
            column: "handled_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_key",
            table: "inbound_messages",
            column: "key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_sender_user_id",
            table: "inbound_messages",
            column: "sender_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_status_received_at",
            table: "inbound_messages",
            columns: new[] { "status", "received_at" });

        migrationBuilder.CreateIndex(
            name: "ix_inbound_messages_ticket_id",
            table: "inbound_messages",
            column: "ticket_id");

        // The single mailbox settings row: empty and off, so nothing is read until an admin sets it up (ADR-0056).
        migrationBuilder.Sql(
            "INSERT INTO inbound_mail_settings (id, host, port, security, user_name, folder, is_enabled, updated_at) " +
            "VALUES ('00000000-0000-7000-8000-00000000e3a2', '', 993, 'ssl_tls', '', 'INBOX', false, now())");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "inbound_mail_settings");

        migrationBuilder.DropTable(
            name: "inbound_messages");
    }
}
