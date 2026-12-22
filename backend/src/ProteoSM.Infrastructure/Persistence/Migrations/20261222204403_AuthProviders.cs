using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222204403_AuthProviders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "auth_providers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                config_version = table.Column<int>(type: "integer", nullable: false),
                tested_version = table.Column<int>(type: "integer", nullable: true),
                last_test_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_test_error = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                last_successful_test_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_auth_providers", x => x.id);
                table.CheckConstraint("ck_auth_providers_type", "type IN ('local', 'ldap', 'entra', 'oidc')");
            });

        migrationBuilder.CreateTable(
            name: "auth_provider_domains",
            columns: table => new
            {
                domain = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_auth_provider_domains", x => new { x.domain, x.provider_id });
                table.ForeignKey(
                    name: "fk_auth_provider_domains_auth_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "auth_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "external_identities",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                authority_key = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                subject_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_sign_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_identities", x => x.id);
                table.ForeignKey(
                    name: "fk_external_identities_auth_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "auth_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_external_identities_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ldap_provider_settings",
            columns: table => new
            {
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                security = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                base_dn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                bind_dn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                bind_password_protected = table.Column<string>(type: "text", nullable: true),
                user_filter = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                username_attribute = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                email_attribute = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                first_name_attribute = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                last_name_attribute = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                unique_id_attribute = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                timeout_seconds = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ldap_provider_settings", x => x.provider_id);
                table.CheckConstraint("ck_ldap_provider_settings_security", "security IN ('ldaps', 'start_tls')");
                table.ForeignKey(
                    name: "fk_ldap_provider_settings_auth_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "auth_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "oidc_provider_settings",
            columns: table => new
            {
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                authority = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                discovery_url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                client_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                client_secret_protected = table.Column<string>(type: "text", nullable: true),
                scopes = table.Column<List<string>>(type: "text[]", nullable: false),
                username_claim = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                email_claim = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                first_name_claim = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                last_name_claim = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                require_verified_email = table.Column<bool>(type: "boolean", nullable: false),
                uses_legacy_callback = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_oidc_provider_settings", x => x.provider_id);
                table.ForeignKey(
                    name: "fk_oidc_provider_settings_auth_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "auth_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ldap_provider_servers",
            columns: table => new
            {
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                port = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ldap_provider_servers", x => new { x.provider_id, x.position });
                table.ForeignKey(
                    name: "fk_ldap_provider_servers_ldap_provider_settings_provider_id",
                    column: x => x.provider_id,
                    principalTable: "ldap_provider_settings",
                    principalColumn: "provider_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_auth_provider_domains_provider_id",
            table: "auth_provider_domains",
            column: "provider_id");

        migrationBuilder.CreateIndex(
            name: "ux_auth_provider_domains_one_default",
            table: "auth_provider_domains",
            column: "domain",
            unique: true,
            filter: "is_default");

        migrationBuilder.CreateIndex(
            name: "ux_auth_providers_display_name",
            table: "auth_providers",
            column: "display_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_auth_providers_one_local",
            table: "auth_providers",
            column: "type",
            unique: true,
            filter: "type = 'local'");

        migrationBuilder.CreateIndex(
            name: "ix_external_identities_provider_id",
            table: "external_identities",
            column: "provider_id");

        migrationBuilder.CreateIndex(
            name: "ux_external_identities_authority_subject",
            table: "external_identities",
            columns: new[] { "authority_key", "subject_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_external_identities_user_authority",
            table: "external_identities",
            columns: new[] { "user_id", "authority_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_oidc_provider_settings_one_legacy_callback",
            table: "oidc_provider_settings",
            column: "uses_legacy_callback",
            unique: true,
            filter: "uses_legacy_callback");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "auth_provider_domains");

        migrationBuilder.DropTable(
            name: "external_identities");

        migrationBuilder.DropTable(
            name: "ldap_provider_servers");

        migrationBuilder.DropTable(
            name: "oidc_provider_settings");

        migrationBuilder.DropTable(
            name: "ldap_provider_settings");

        migrationBuilder.DropTable(
            name: "auth_providers");
    }
}
