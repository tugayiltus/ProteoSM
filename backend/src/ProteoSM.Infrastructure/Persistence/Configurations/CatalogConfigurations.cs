using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Problems;
using ProteoSM.Domain.Releases;
using ProteoSM.Domain.Tasks;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", table => table.HasCheckConstraint("ck_categories_scope", SnakeCaseEnumConversion<CategoryScope>.CheckSql("scope")));
        builder.ConfigureEntityBase();
        builder.Property(c => c.Name).HasMaxLength(Category.NameMaxLength).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(Category.NameMaxLength).IsRequired();
        builder.Property(c => c.Scope).HasEnumName();
        builder.HasIndex(c => new { c.ParentId, c.NormalizedName }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestTypeConfiguration : IEntityTypeConfiguration<RequestType>
{
    public void Configure(EntityTypeBuilder<RequestType> builder)
    {
        builder.ToTable("request_types");
        builder.ConfigureEntityBase();
        builder.Property(r => r.Name).HasMaxLength(RequestType.NameMaxLength).IsRequired();
        builder.Property(r => r.NormalizedName).HasMaxLength(RequestType.NameMaxLength).IsRequired();
        builder.HasIndex(r => r.NormalizedName).IsUnique();
    }
}

internal sealed class ServiceOptionConfiguration : IEntityTypeConfiguration<ServiceOption>
{
    public void Configure(EntityTypeBuilder<ServiceOption> builder)
    {
        builder.ToTable("service_options");
        builder.ConfigureEntityBase();
        builder.Property(o => o.Title).HasMaxLength(ServiceOption.TitleMaxLength).IsRequired();
        builder.Property(o => o.NormalizedTitle).HasMaxLength(ServiceOption.TitleMaxLength).IsRequired();
        builder.Property(o => o.Summary).HasMaxLength(ServiceOption.SummaryMaxLength);
        builder.HasIndex(o => o.NormalizedTitle).IsUnique();
        builder.HasIndex(o => new { o.IsActive, o.SortOrder });
        builder.HasOne<RequestType>().WithMany().HasForeignKey(o => o.RequestTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Services.Service>().WithMany().HasForeignKey(o => o.ServiceId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketCounterConfiguration : IEntityTypeConfiguration<TicketCounter>
{
    /// <summary>Ticket kinds plus the record types that share the counter table (<see cref="TicketNumberGenerator"/>).</summary>
    private static readonly string CounterKindCheckSql =
        $"kind IN ({string.Join(", ", Enum.GetValues<Domain.Tickets.TicketKind>()
            .Select(kind => JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString()))
            .Concat([ChangeNumber.CounterKind, ProblemNumber.CounterKind, ReleaseNumber.CounterKind, TaskNumber.CounterKind])
            .Select(kind => $"'{kind}'"))})";

    public void Configure(EntityTypeBuilder<TicketCounter> builder)
    {
        builder.ToTable("ticket_counters", table => table.HasCheckConstraint("ck_ticket_counters_kind", CounterKindCheckSql));
        builder.HasKey(c => new { c.Kind, c.Year });
        builder.Property(c => c.Kind).HasMaxLength(SnakeCaseEnumConversion<Domain.Tickets.TicketKind>.MaxLength);
    }
}

internal sealed class AssetTagCounterConfiguration : IEntityTypeConfiguration<AssetTagCounter>
{
    public void Configure(EntityTypeBuilder<AssetTagCounter> builder)
    {
        builder.ToTable(AssetTagGenerator.CounterTable);
        builder.HasKey(c => c.Year);
        builder.Property(c => c.Year).ValueGeneratedNever();
    }
}

internal sealed class LdapSignInFailureConfiguration : IEntityTypeConfiguration<LdapSignInFailure>
{
    public void Configure(EntityTypeBuilder<LdapSignInFailure> builder)
    {
        builder.ToTable(LdapSignInThrottle.TableName);
        builder.HasKey(f => f.Key);
        builder.Property(f => f.Key).HasMaxLength(Domain.Users.User.EmailMaxLength + LdapKeyPrefixLength);
    }

    /// <summary>Room for the <c>ldap:</c> prefix of the throttle key.</summary>
    private const int LdapKeyPrefixLength = 8;
}
