using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Email;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class InboundMailSettingsConfiguration : IEntityTypeConfiguration<InboundMailSettings>
{
    public void Configure(EntityTypeBuilder<InboundMailSettings> builder)
    {
        builder.ToTable("inbound_mail_settings", table =>
        {
            table.HasCheckConstraint("ck_inbound_mail_settings_port", $"port BETWEEN {InboundMailSettings.MinPort} AND {InboundMailSettings.MaxPort}");
            table.HasCheckConstraint("ck_inbound_mail_settings_security", "security <> 'none'");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Version).IsRowVersion();
        builder.Property(s => s.Security).HasConversion(SnakeCaseEnumConversion<EmailSecurity>.Converter).HasMaxLength(SnakeCaseEnumConversion<EmailSecurity>.MaxLength);
        builder.Property(s => s.Host).HasMaxLength(InboundMailSettings.HostMaxLength);
        builder.Property(s => s.UserName).HasMaxLength(InboundMailSettings.UserNameMaxLength);
        builder.Property(s => s.Folder).HasMaxLength(InboundMailSettings.FolderMaxLength);
        builder.Property(s => s.LastTestErrorCode).HasMaxLength(InboundMailSettings.LastTestErrorCodeMaxLength);
        builder.Ignore(s => s.IsConfigured);
        builder.Ignore(s => s.IsTested);
    }
}

internal sealed class InboundMessageConfiguration : IEntityTypeConfiguration<InboundMessage>
{
    public void Configure(EntityTypeBuilder<InboundMessage> builder)
    {
        builder.ToTable("inbound_messages", table => table.HasCheckConstraint("ck_inbound_messages_status", SnakeCaseEnumConversion<InboundMessageStatus>.CheckSql("status")));
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Version).IsRowVersion();
        builder.Property(m => m.Key).HasMaxLength(InboundMessage.KeyMaxLength);
        builder.HasIndex(m => m.Key).IsUnique();
        builder.Property(m => m.FromAddress).HasMaxLength(InboundMessage.FromAddressMaxLength);
        builder.Property(m => m.FromName).HasMaxLength(InboundMessage.FromNameMaxLength);
        builder.Property(m => m.Subject).HasMaxLength(InboundMessage.SubjectMaxLength);
        builder.Property(m => m.Body).HasMaxLength(InboundMessage.BodyMaxLength);
        builder.Property(m => m.OriginalText).HasMaxLength(InboundMessage.OriginalMaxLength);
        builder.Property(m => m.DiscardNote).HasMaxLength(InboundMessage.DiscardNoteMaxLength);
        builder.Property(m => m.Status).HasConversion(SnakeCaseEnumConversion<InboundMessageStatus>.Converter).HasMaxLength(SnakeCaseEnumConversion<InboundMessageStatus>.MaxLength);
        builder.Property(m => m.Reason).HasConversion(SnakeCaseEnumConversion<InboundReviewReason>.Converter).HasMaxLength(SnakeCaseEnumConversion<InboundReviewReason>.MaxLength);
        // The review queue lists waiting messages, newest first.
        builder.HasIndex(m => new { m.Status, m.ReceivedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.SenderUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.HandledById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(m => m.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketComment>().WithMany().HasForeignKey(m => m.CommentId).OnDelete(DeleteBehavior.Restrict);
    }
}
