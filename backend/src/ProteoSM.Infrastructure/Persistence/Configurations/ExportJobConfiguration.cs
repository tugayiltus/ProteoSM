using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Reports;
using ProteoSM.Domain.Users;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class ExportJobConfiguration : IEntityTypeConfiguration<ExportJob>
{
    private const string JsonColumnType = "jsonb";

    public void Configure(EntityTypeBuilder<ExportJob> builder)
    {
        builder.ToTable("export_jobs", table =>
        {
            table.HasCheckConstraint("ck_export_jobs_status", SnakeCaseEnumConversion<ExportJobStatus>.CheckSql("status"));
            table.HasCheckConstraint("ck_export_jobs_report", SnakeCaseEnumConversion<ReportName>.CheckSql("report"));
            table.HasCheckConstraint("ck_export_jobs_part", SnakeCaseEnumConversion<ReportDrillPart>.CheckSql("part"));
        });
        builder.ConfigureEntityBase();

        builder.Property(j => j.Report).HasEnumName();
        builder.Property(j => j.Metric).HasMaxLength(ExportJob.MetricMaxLength).IsRequired();
        builder.Property(j => j.Bucket).HasMaxLength(ExportJob.BucketMaxLength);
        builder.Property(j => j.Part).HasEnumName();
        builder.Property(j => j.Filters).HasColumnType(JsonColumnType).IsRequired();
        builder.Property(j => j.Status).HasEnumName();
        builder.Property(j => j.FileKey).HasMaxLength(ExportJob.FileKeyMaxLength);
        builder.Property(j => j.LastError).HasMaxLength(ExportJob.LastErrorMaxLength);
        builder.Property(j => j.CreatedAt).IsRequired();

        // "My exports" lists a creator's jobs newest first; the runner and cleanup look jobs up by status.
        builder.HasIndex(j => new { j.CreatedBy, j.CreatedAt });
        builder.HasIndex(j => j.Status);

        // The claim scans only open rows; the plain status index grows with every finished export.
        builder.HasIndex(j => j.Id).HasFilter("status IN ('pending', 'running')").HasDatabaseName("ix_export_jobs_open");

        builder.HasOne<User>().WithMany().HasForeignKey(j => j.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
