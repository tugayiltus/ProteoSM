using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Organization;
using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Services;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class OutageConfiguration : IEntityTypeConfiguration<Outage>
{
    public void Configure(EntityTypeBuilder<Outage> builder)
    {
        builder.ToTable("outages", table => table.HasCheckConstraint("ck_outages_status", SnakeCaseEnumConversion<OutageStatus>.CheckSql("status")));
        builder.ConfigureEntityBase();
        builder.Property(o => o.Status).HasEnumName();
        builder.Property(o => o.InternalNote).HasMaxLength(Outage.NoteMaxLength);
        builder.Property(o => o.PublicText).HasMaxLength(Outage.PublicTextMaxLength);
        // One active outage per service (ADR-0054).
        builder.HasIndex(o => o.ServiceId, "ux_outages_service_id_active").IsUnique().HasFilter("status = 'active'");
        builder.HasIndex(o => new { o.Status, o.StartedAt }).HasDatabaseName("ix_outages_status_started_at");
        builder.HasIndex(o => o.ServiceId, "ix_outages_service_id");
        builder.HasOne<Service>().WithMany().HasForeignKey(o => o.ServiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.CoordinatorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.DeclaredById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(o => o.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OutageUpdateConfiguration : IEntityTypeConfiguration<OutageUpdate>
{
    public void Configure(EntityTypeBuilder<OutageUpdate> builder)
    {
        builder.ToTable("outage_updates");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Text).HasMaxLength(OutageUpdate.TextMaxLength).IsRequired();
        builder.HasIndex(u => new { u.OutageId, u.CreatedAt }).HasDatabaseName("ix_outage_updates_outage_id_created_at");
        builder.HasOne<Outage>().WithMany().HasForeignKey(u => u.OutageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(u => u.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OutageTicketLinkConfiguration : IEntityTypeConfiguration<OutageTicketLink>
{
    public void Configure(EntityTypeBuilder<OutageTicketLink> builder)
    {
        builder.ToTable("outage_tickets");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        // An incident belongs to at most one outage.
        builder.HasIndex(l => l.TicketId).IsUnique().HasDatabaseName("ux_outage_tickets_ticket_id");
        builder.HasIndex(l => l.OutageId).HasDatabaseName("ix_outage_tickets_outage_id");
        builder.HasOne<Outage>().WithMany().HasForeignKey(l => l.OutageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(l => l.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(l => l.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
