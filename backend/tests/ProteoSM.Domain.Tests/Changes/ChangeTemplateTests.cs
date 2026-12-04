using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Tests.Changes;

public sealed class ChangeTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static ChangeTemplateDraft Draft(string name = " VPN sertifika yenileme ", params ChangeTemplateTaskDraft[] tasks) =>
        new(name, null, Level.Low, Level.Medium, null, " Uygula ", "Doğrula", " ", tasks);

    [Fact]
    public void Create_trims_the_text_keeps_task_order_and_starts_active_at_revision_one()
    {
        var template = ChangeTemplate.Create(
            Draft(tasks: [new(ChangePhase.Implementation, " Sertifikayı yükle "), new(ChangePhase.Preparation, "Yedek al")]), Now);

        Assert.True(template.IsActive);
        Assert.Equal(1, template.Revision);
        Assert.Equal("VPN sertifika yenileme", template.Name);
        Assert.Equal("Uygula", template.ImplementationPlan);
        Assert.Null(template.BackoutPlan);
        Assert.Equal(["Sertifikayı yükle", "Yedek al"], template.Tasks.OrderBy(t => t.Position).Select(t => t.Title));
        Assert.Equal(ChangePhase.Implementation, template.Tasks[0].Phase);
    }

    [Fact]
    public void Update_replaces_the_tasks_counts_the_revision_and_may_deactivate()
    {
        var template = ChangeTemplate.Create(Draft(tasks: [new(ChangePhase.Implementation, "Eski")]), Now);
        template.Update(Draft("Yeni ad", new ChangeTemplateTaskDraft(ChangePhase.Verification, "Kontrol et")), isActive: false, Now.AddDays(1));

        Assert.False(template.IsActive);
        Assert.Equal(2, template.Revision);
        Assert.Equal("Kontrol et", Assert.Single(template.Tasks).Title);
        Assert.Equal(Now.AddDays(1), template.UpdatedAt);
    }
}
