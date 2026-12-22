using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProteoSM.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Takes the single login method (ADR-0030) over into provider rows (ADR-0063). auth_settings and the two id columns on
    /// users are only read, so the previous version still runs on this schema. Encrypted values are copied as they are.
    /// </summary>
    public partial class _20261222204435_AuthProvidersBackfill : Migration
    {
        private const string LocalId = "00000000-0000-7000-8000-0000000010ca";
        private const string EntraId = "00000000-0000-7000-8000-0000000010e1";
        private const string LdapId = "00000000-0000-7000-8000-0000000010d1";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The active method passed its connection test before it was switched on; any other one is tested again first.
            // A provider is also created for linked users without settings, so that no link is lost.
            migrationBuilder.Sql(
                $"""
                INSERT INTO auth_providers (id, type, display_name, is_enabled, display_order, config_version, tested_version, created_at, updated_at)
                SELECT '{LocalId}'::uuid, 'local', 'ProteoSM', method = 'local', 0, 1, NULL, now(), now()
                FROM auth_settings
                UNION ALL
                SELECT '{EntraId}'::uuid, 'entra', 'Microsoft', method = 'entra', 1, 1, CASE WHEN method = 'entra' THEN 1 END, now(), now()
                FROM auth_settings
                WHERE method = 'entra' OR entra_tenant_id <> '' OR EXISTS (SELECT 1 FROM users WHERE entra_object_id IS NOT NULL)
                UNION ALL
                SELECT '{LdapId}'::uuid, 'ldap', 'Active Directory', method = 'ldap', 2, 1, CASE WHEN method = 'ldap' THEN 1 END, now(), now()
                FROM auth_settings
                WHERE method = 'ldap' OR ldap_host <> '' OR EXISTS (SELECT 1 FROM users WHERE ldap_object_guid IS NOT NULL);
                """);

            migrationBuilder.Sql(
                $"""
                INSERT INTO oidc_provider_settings (provider_id, tenant_id, authority, client_id, client_secret_protected, scopes, username_claim, email_claim, first_name_claim, last_name_claim, require_verified_email, uses_legacy_callback)
                SELECT p.id, s.entra_tenant_id, '', s.entra_client_id, s.entra_client_secret_protected, ARRAY['openid', 'profile', 'email'], 'preferred_username', 'preferred_username', 'given_name', 'family_name', false, true
                FROM auth_providers p CROSS JOIN auth_settings s
                WHERE p.id = '{EntraId}';

                INSERT INTO auth_provider_domains (domain, provider_id, is_default)
                SELECT DISTINCT lower(d.domain), p.id, true
                FROM auth_providers p CROSS JOIN auth_settings s CROSS JOIN LATERAL unnest(s.entra_allowed_domains) AS d(domain)
                WHERE p.id = '{EntraId}';
                """);

            migrationBuilder.Sql(
                $"""
                INSERT INTO ldap_provider_settings (provider_id, security, base_dn, bind_dn, bind_password_protected, user_filter, username_attribute, email_attribute, first_name_attribute, last_name_attribute, unique_id_attribute, timeout_seconds)
                SELECT p.id, s.ldap_security, s.ldap_base_dn, s.ldap_bind_dn, s.ldap_bind_password_protected, s.ldap_user_filter, 'sAMAccountName', 'mail', 'givenName', 'sn', 'objectGUID', 10
                FROM auth_providers p CROSS JOIN auth_settings s
                WHERE p.id = '{LdapId}';

                INSERT INTO ldap_provider_servers (provider_id, position, host, port)
                SELECT p.id, 0, s.ldap_host, s.ldap_port
                FROM auth_providers p CROSS JOIN auth_settings s
                WHERE p.id = '{LdapId}' AND s.ldap_host <> '';
                """);

            migrationBuilder.Sql(
                $"""
                INSERT INTO external_identities (id, user_id, provider_id, authority_key, subject_id, linked_at)
                SELECT gen_random_uuid(), u.id, '{EntraId}'::uuid, 'entra:' || lower(s.entra_tenant_id), u.entra_object_id, now()
                FROM users u CROSS JOIN auth_settings s
                WHERE u.entra_object_id IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), u.id, '{LdapId}'::uuid, 'ldap:{LdapId}', u.ldap_object_guid::text, now()
                FROM users u
                WHERE u.ldap_object_guid IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Settings, domains and identities go with their provider; the old columns still hold what Up read.
            migrationBuilder.Sql("DELETE FROM auth_providers;");
        }
    }
}
