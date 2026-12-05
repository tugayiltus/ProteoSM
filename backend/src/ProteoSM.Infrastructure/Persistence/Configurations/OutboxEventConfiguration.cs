using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Notifications;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    private const string JsonColumnType = "jsonb";

    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("notification_outbox", table =>
            table.HasCheckConstraint("ck_notification_outbox_status", SnakeCaseEnumConversion<OutboxStatus>.CheckSql("status")));
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.EventType).HasMaxLength(OutboxEvent.EventTypeMaxLength).IsRequired();
        builder.Property(e => e.Payload).HasColumnType(JsonColumnType).IsRequired();
        builder.Property(e => e.Status).HasEnumName();

        // No FK on ticket_id/user_id: an event must survive the ticket or user it names being changed further.
        builder.Property(e => e.SubjectType).HasMaxLength(OutboxSubjectTypes.MaxLength);
        builder.HasIndex(e => e.TicketId);
        builder.HasIndex(e => new { e.SubjectType, e.SubjectId });
        builder.HasIndex(e => e.Status);

        // The claim scans only open rows; the plain status index grows with every dispatched event.
        builder.HasIndex(e => e.Id).HasFilter("status = 'pending'").HasDatabaseName("ix_notification_outbox_open");

        // RowLease.ClaimAsync (ADR-0014) requires a nullable locked_until timestamptz column on the claimed type.
        builder.Property(e => e.LockedUntil);
        builder.Property(e => e.DispatchedAt);
        builder.Property(e => e.Attempts).IsRequired();
        builder.Property(e => e.LastError).HasMaxLength(EmailDelivery.LastErrorMaxLength);
        builder.Property(e => e.SkipReason).HasMaxLength(OutboxEvent.SkipReasonMaxLength);
    }
}
