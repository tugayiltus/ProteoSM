using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Operations;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class WorkerHeartbeatConfiguration : IEntityTypeConfiguration<WorkerHeartbeat>
{
    public void Configure(EntityTypeBuilder<WorkerHeartbeat> builder)
    {
        builder.ToTable("worker_heartbeats");
        builder.ConfigureEntityBase();

        builder.Property(h => h.Job).HasMaxLength(WorkerHeartbeat.JobMaxLength).IsRequired();
        builder.Property(h => h.Instance).HasMaxLength(WorkerHeartbeat.InstanceMaxLength).IsRequired();
        builder.Property(h => h.LastError).HasMaxLength(WorkerHeartbeat.ErrorMaxLength);
        builder.Property(h => h.AlertedRunAt);

        // HeartbeatRecorder upserts on this pair.
        builder.HasIndex(h => new { h.Job, h.Instance }).IsUnique();
    }
}
