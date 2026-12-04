using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Organization;
using ProteoSM.Domain.Services;
using ProteoSM.Domain.Tasks;
using ProteoSM.Domain.Tickets;
using ProteoSM.Infrastructure.Persistence.Converters;

namespace ProteoSM.Infrastructure.Persistence.Configurations;

internal sealed class ChangeTemplateConfiguration : IEntityTypeConfiguration<ChangeTemplate>
{
    private const string TemplateIdColumn = "TemplateId";

    public void Configure(EntityTypeBuilder<ChangeTemplate> builder)
    {
        builder.ToTable("change_templates", table =>
        {
            table.HasCheckConstraint("ck_change_templates_risk", SnakeCaseEnumConversion<Level>.CheckSql("risk"));
            table.HasCheckConstraint("ck_change_templates_impact", SnakeCaseEnumConversion<Level>.CheckSql("impact"));
        });
        builder.ConfigureEntityBase();
        builder.Property(t => t.Name).HasMaxLength(ChangeTemplate.NameMaxLength).IsRequired();
        builder.Property(t => t.Risk).HasEnumName();
        builder.Property(t => t.Impact).HasEnumName();
        builder.Property(t => t.ImplementationPlan).HasMaxLength(ChangeRequest.TextMaxLength);
        builder.Property(t => t.VerificationPlan).HasMaxLength(ChangeRequest.TextMaxLength);
        builder.Property(t => t.BackoutPlan).HasMaxLength(ChangeRequest.TextMaxLength);
        builder.HasIndex(t => t.Name).IsUnique().HasDatabaseName("ux_change_templates_name");
        builder.HasOne<Team>().WithMany().HasForeignKey(t => t.OwnerTeamId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Service>().WithMany().HasForeignKey(t => t.ServiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Tasks).WithOne().HasForeignKey(TemplateIdColumn).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Tasks).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ChangeTemplateTaskConfiguration : IEntityTypeConfiguration<ChangeTemplateTask>
{
    public void Configure(EntityTypeBuilder<ChangeTemplateTask> builder)
    {
        builder.ToTable("change_template_tasks", table => table.HasCheckConstraint("ck_change_template_tasks_phase", SnakeCaseEnumConversion<ChangePhase>.CheckSql("phase")));
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Phase).HasEnumName();
        builder.Property(t => t.Title).HasMaxLength(WorkTask.TitleMaxLength).IsRequired();
    }
}

internal sealed class ChangeFollowUpConfiguration : IEntityTypeConfiguration<ChangeFollowUp>
{
    public void Configure(EntityTypeBuilder<ChangeFollowUp> builder)
    {
        builder.ToTable("change_follow_ups");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Text).HasMaxLength(ChangeFollowUp.TextMaxLength).IsRequired();
        builder.HasIndex(f => new { f.ChangeId, f.Position }).IsUnique().HasDatabaseName("ux_change_follow_ups_change_id_position");
        builder.HasOne<ChangeRequest>().WithMany().HasForeignKey(f => f.ChangeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkTask>().WithMany().HasForeignKey(f => f.TaskId).OnDelete(DeleteBehavior.Restrict);
    }
}
