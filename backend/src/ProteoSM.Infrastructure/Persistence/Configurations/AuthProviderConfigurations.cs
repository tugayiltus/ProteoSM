using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class AuthProviderConfiguration : IEntityTypeConfiguration<AuthProvider>
{
    private const int ErrorCodeMaxLength = 100;

    public void Configure(EntityTypeBuilder<AuthProvider> builder)
    {
        builder.ToTable("auth_providers", table => table.HasCheckConstraint("ck_auth_providers_type", SnakeCaseEnumConversion<AuthProviderType>.CheckSql("type")));
        builder.ConfigureEntityBase();
        builder.Property(p => p.Type).HasEnumName();
        builder.Property(p => p.DisplayName).HasMaxLength(AuthProvider.NameMaxLength).IsRequired();
        builder.Property(p => p.LastTestError).HasMaxLength(ErrorCodeMaxLength);
        builder.HasIndex(p => p.DisplayName).IsUnique().HasDatabaseName("ux_auth_providers_display_name");
        builder.HasIndex(p => p.Type).IsUnique().HasFilter("type = 'local'").HasDatabaseName("ux_auth_providers_one_local");
        builder.HasOne(p => p.Ldap).WithOne().HasForeignKey<LdapProviderSettings>(s => s.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.Oidc).WithOne().HasForeignKey<OidcProviderSettings>(s => s.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Domains).WithOne().HasForeignKey(d => d.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Domains).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AuthProviderDomainConfiguration : IEntityTypeConfiguration<AuthProviderDomain>
{
    public void Configure(EntityTypeBuilder<AuthProviderDomain> builder)
    {
        builder.ToTable("auth_provider_domains");
        builder.HasKey(d => new { d.Domain, d.ProviderId });
        builder.Property(d => d.Domain).HasMaxLength(EmailDomain.MaxLength).ValueGeneratedNever();
        // Automatic routing has one target per domain; alternatives are picked by hand.
        builder.HasIndex(d => d.Domain).IsUnique().HasFilter("is_default").HasDatabaseName("ux_auth_provider_domains_one_default");
    }
}

internal sealed class LdapProviderSettingsConfiguration : IEntityTypeConfiguration<LdapProviderSettings>
{
    public void Configure(EntityTypeBuilder<LdapProviderSettings> builder)
    {
        builder.ToTable("ldap_provider_settings", table => table.HasCheckConstraint("ck_ldap_provider_settings_security", SnakeCaseEnumConversion<LdapSecurity>.CheckSql("security")));
        builder.HasKey(s => s.ProviderId);
        builder.Property(s => s.ProviderId).ValueGeneratedNever();
        builder.Property(s => s.Security).HasEnumName();
        builder.Property(s => s.BaseDn).HasMaxLength(LdapProviderSettings.TextMaxLength);
        builder.Property(s => s.BindDn).HasMaxLength(LdapProviderSettings.TextMaxLength);
        builder.Property(s => s.UserFilter).HasMaxLength(LdapProviderSettings.TextMaxLength);
        builder.Property(s => s.UsernameAttribute).HasMaxLength(LdapProviderSettings.AttributeMaxLength);
        builder.Property(s => s.EmailAttribute).HasMaxLength(LdapProviderSettings.AttributeMaxLength);
        builder.Property(s => s.FirstNameAttribute).HasMaxLength(LdapProviderSettings.AttributeMaxLength);
        builder.Property(s => s.LastNameAttribute).HasMaxLength(LdapProviderSettings.AttributeMaxLength);
        builder.Property(s => s.UniqueIdAttribute).HasMaxLength(LdapProviderSettings.AttributeMaxLength);
        builder.HasMany(s => s.Servers).WithOne().HasForeignKey(s => s.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Servers).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LdapProviderServerConfiguration : IEntityTypeConfiguration<LdapProviderServer>
{
    public void Configure(EntityTypeBuilder<LdapProviderServer> builder)
    {
        builder.ToTable("ldap_provider_servers");
        builder.HasKey(s => new { s.ProviderId, s.Position });
        builder.Property(s => s.ProviderId).ValueGeneratedNever();
        builder.Property(s => s.Position).ValueGeneratedNever();
        builder.Property(s => s.Host).HasMaxLength(LdapProviderServer.HostMaxLength);
    }
}

internal sealed class OidcProviderSettingsConfiguration : IEntityTypeConfiguration<OidcProviderSettings>
{
    public void Configure(EntityTypeBuilder<OidcProviderSettings> builder)
    {
        builder.ToTable("oidc_provider_settings");
        builder.HasKey(s => s.ProviderId);
        builder.Property(s => s.ProviderId).ValueGeneratedNever();
        builder.Property(s => s.TenantId).HasMaxLength(OidcProviderSettings.TextMaxLength);
        builder.Property(s => s.Authority).HasMaxLength(OidcProviderSettings.TextMaxLength);
        builder.Property(s => s.DiscoveryUrl).HasMaxLength(OidcProviderSettings.TextMaxLength);
        builder.Property(s => s.ClientId).HasMaxLength(OidcProviderSettings.TextMaxLength);
        builder.Property(s => s.UsernameClaim).HasMaxLength(OidcProviderSettings.ClaimMaxLength);
        builder.Property(s => s.EmailClaim).HasMaxLength(OidcProviderSettings.ClaimMaxLength);
        builder.Property(s => s.FirstNameClaim).HasMaxLength(OidcProviderSettings.ClaimMaxLength);
        builder.Property(s => s.LastNameClaim).HasMaxLength(OidcProviderSettings.ClaimMaxLength);
        builder.HasIndex(s => s.UsesLegacyCallback).IsUnique().HasFilter("uses_legacy_callback").HasDatabaseName("ux_oidc_provider_settings_one_legacy_callback");
    }
}

internal sealed class ExternalIdentityConfiguration : IEntityTypeConfiguration<ExternalIdentity>
{
    public void Configure(EntityTypeBuilder<ExternalIdentity> builder)
    {
        builder.ToTable("external_identities");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.AuthorityKey).HasMaxLength(AuthorityKeys.MaxLength);
        builder.Property(i => i.SubjectId).HasMaxLength(ExternalIdentity.SubjectMaxLength);
        builder.HasIndex(i => new { i.AuthorityKey, i.SubjectId }).IsUnique().HasDatabaseName("ux_external_identities_authority_subject");
        builder.HasIndex(i => new { i.UserId, i.AuthorityKey }).IsUnique().HasDatabaseName("ux_external_identities_user_authority");
        builder.HasIndex(i => i.ProviderId);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AuthProvider>().WithMany().HasForeignKey(i => i.ProviderId).OnDelete(DeleteBehavior.Cascade);
    }
}
