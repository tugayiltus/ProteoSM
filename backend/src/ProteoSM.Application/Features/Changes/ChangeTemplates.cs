using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Tasks;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Tasks;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Changes;

public sealed record ChangeTemplateTaskItem(ChangePhase Phase, string Title);

/// <summary>A change template as admins edit it and staff copy it (ADR-0055).</summary>
public sealed record ChangeTemplateItem(
    Guid Id, string Name, Guid? OwnerTeamId, string? OwnerTeamName, Level Risk, Level Impact, Guid? ServiceId, string? ServiceName,
    string? ImplementationPlan, string? VerificationPlan, string? BackoutPlan, IReadOnlyList<ChangeTemplateTaskItem> Tasks,
    bool IsActive, int Revision, DateTimeOffset UpdatedAt, uint Version);

internal sealed class ChangeTemplateDraftValidator : AbstractValidator<ChangeTemplateDraft>
{
    public ChangeTemplateDraftValidator()
    {
        RuleFor(d => d.Name).NotEmpty().MaximumLength(ChangeTemplate.NameMaxLength);
        RuleFor(d => d.Risk).IsInEnum();
        RuleFor(d => d.Impact).IsInEnum();
        RuleFor(d => d.ImplementationPlan).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.VerificationPlan).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.BackoutPlan).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.Tasks).NotNull().Must(t => t.Count <= ChangeTemplate.MaxTasks)
            .WithMessage($"At most {ChangeTemplate.MaxTasks} tasks per template.");
        RuleForEach(d => d.Tasks).ChildRules(t =>
        {
            t.RuleFor(x => x.Phase).IsInEnum();
            t.RuleFor(x => x.Title).NotEmpty().MaximumLength(WorkTask.TitleMaxLength);
        });
    }
}

internal static class ChangeTemplateQueries
{
    /// <summary>Enough for one company's recurring changes on one page.</summary>
    public const int MaxListed = 200;

    public static async Task<IReadOnlyList<ChangeTemplateItem>> ListAsync(IAppDbContext db, bool activeOnly, CancellationToken cancellationToken)
    {
        var rows = await db.ChangeTemplates.AsNoTracking().Include(t => t.Tasks)
            .Where(t => !activeOnly || t.IsActive)
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Take(MaxListed)
            .Select(t => new
            {
                Template = t,
                TeamName = db.Teams.Where(team => team.Id == t.OwnerTeamId).Select(team => team.Name).FirstOrDefault(),
                ServiceName = db.Services.Where(s => s.Id == t.ServiceId).Select(s => s.Name).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => ToItem(r.Template, r.TeamName, r.ServiceName))];
    }

    public static async Task<ChangeTemplateItem> ItemAsync(IAppDbContext db, ChangeTemplate template, CancellationToken cancellationToken) =>
        ToItem(
            template,
            await db.Teams.AsNoTracking().Where(t => t.Id == template.OwnerTeamId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken),
            await db.Services.AsNoTracking().Where(s => s.Id == template.ServiceId).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken));

    public static object AuditValues(ChangeTemplate t) =>
        new { t.Name, t.OwnerTeamId, t.Risk, t.Impact, t.ServiceId, t.IsActive, t.Revision, Tasks = t.Tasks.OrderBy(x => x.Position).Select(x => new { x.Phase, x.Title }) };

    private static ChangeTemplateItem ToItem(ChangeTemplate t, string? teamName, string? serviceName) => new(
        t.Id, t.Name, t.OwnerTeamId, teamName, t.Risk, t.Impact, t.ServiceId, serviceName, t.ImplementationPlan, t.VerificationPlan, t.BackoutPlan,
        [.. t.Tasks.OrderBy(x => x.Position).Select(x => new ChangeTemplateTaskItem(x.Phase, x.Title))], t.IsActive, t.Revision, t.UpdatedAt, t.Version);
}

internal static class ChangeTemplateRules
{
    public static async Task EnsureReferencesAsync(IAppDbContext db, ChangeTemplateDraft draft, CancellationToken cancellationToken)
    {
        if (draft.OwnerTeamId is { } teamId && !await db.Teams.AnyAsync(t => t.Id == teamId, cancellationToken))
        {
            throw new NotFoundException(AuditEntityTypes.Team);
        }

        if (draft.ServiceId is { } serviceId && !await db.Services.AnyAsync(s => s.Id == serviceId, cancellationToken))
        {
            throw new NotFoundException(AuditEntityTypes.Service);
        }
    }

    public static async Task SaveAsync(IAppDbContext db, CancellationToken cancellationToken) =>
        await db.SaveTranslatingDuplicateAsync(ErrorCodes.ChangeTemplateNameTaken, "A template with this name exists.", cancellationToken);
}

/// <summary>Admins see every template, inactive ones included.</summary>
public sealed class ListChangeTemplatesHandler(IAppDbContext db)
{
    public Task<IReadOnlyList<ChangeTemplateItem>> HandleAsync(CancellationToken cancellationToken) =>
        ChangeTemplateQueries.ListAsync(db, activeOnly: false, cancellationToken);
}

/// <summary>IT staff and admins pick from the active templates when they open a change; employees get not found.</summary>
public sealed class ListActiveChangeTemplatesHandler(IAppDbContext db, ChangeScope scope)
{
    public async Task<IReadOnlyList<ChangeTemplateItem>> HandleAsync(CancellationToken cancellationToken)
    {
        await scope.StaffViewerAsync(cancellationToken);
        return await ChangeTemplateQueries.ListAsync(db, activeOnly: true, cancellationToken);
    }
}

public sealed record CreateChangeTemplateCommand(ChangeTemplateDraft Draft);

public sealed class CreateChangeTemplateHandler(IAppDbContext db, IValidator<ChangeTemplateDraft> validator, IAuditLog audit, TimeProvider clock)
{
    public async Task<ChangeTemplateItem> HandleAsync(CreateChangeTemplateCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command.Draft, cancellationToken);
        await ChangeTemplateRules.EnsureReferencesAsync(db, command.Draft, cancellationToken);
        var template = ChangeTemplate.Create(command.Draft, clock.GetUtcNow());
        db.ChangeTemplates.Add(template);
        audit.Record(AuditActions.ChangeTemplateCreated, AuditEntityTypes.ChangeTemplate, template.Id, newValues: ChangeTemplateQueries.AuditValues(template));
        await ChangeTemplateRules.SaveAsync(db, cancellationToken);
        return await ChangeTemplateQueries.ItemAsync(db, template, cancellationToken);
    }
}

public sealed record UpdateChangeTemplateCommand(Guid Id, uint Version, ChangeTemplateDraft Draft, bool IsActive);

/// <summary>Edits reach only changes made later; existing changes keep the text they copied (ADR-0055).</summary>
public sealed class UpdateChangeTemplateHandler(IAppDbContext db, IValidator<ChangeTemplateDraft> validator, IAuditLog audit, TimeProvider clock)
{
    public async Task<ChangeTemplateItem> HandleAsync(UpdateChangeTemplateCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command.Draft, cancellationToken);
        var template = await db.ChangeTemplates.Include(t => t.Tasks).SingleOrDefaultAsync(t => t.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.ChangeTemplate);
        db.SetExpectedVersion(template, command.Version);
        await ChangeTemplateRules.EnsureReferencesAsync(db, command.Draft, cancellationToken);
        var before = ChangeTemplateQueries.AuditValues(template);
        template.Update(command.Draft, command.IsActive, clock.GetUtcNow());
        audit.Record(AuditActions.ChangeTemplateUpdated, AuditEntityTypes.ChangeTemplate, template.Id, before, ChangeTemplateQueries.AuditValues(template));
        await ChangeTemplateRules.SaveAsync(db, cancellationToken);
        return await ChangeTemplateQueries.ItemAsync(db, template, cancellationToken);
    }
}

/// <summary>Creates the ordinary tasks a template or a closing review asks for, with history and audit like a manual task.</summary>
public sealed class ChangeTaskFactory(IAppDbContext db, ITicketNumberGenerator numbers, IAuditLog audit, ICompanyClock companyClock)
{
    /// <summary>Generated tasks start unassigned at the normal priority; the team plans them like any other task.</summary>
    public const Priority DefaultPriority = Priority.P3;

    public async Task<WorkTask> AddAsync(
        string title, Guid teamId, Guid? changeId, ChangePhase? phase, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var year = companyClock.YearOf(now);
        var number = TaskNumber.Format(year, await numbers.NextAsync(TaskNumber.CounterKind, year, cancellationToken));
        var task = WorkTask.Create(number, title, null, teamId, null, DefaultPriority, null, null, changeId, phase, actorId, now);
        db.WorkTasks.Add(task);
        TaskHistory.Record(db, task, TaskEventKind.Created, actorId, now, new { task.TeamId, task.AssigneeId, task.TicketId, task.ChangeId, task.Phase });
        audit.Record(AuditActions.TaskCreated, AuditEntityTypes.Task, task.Id, newValues: new { task.Number, task.TeamId, task.AssigneeId, task.TicketId, task.ChangeId, task.Phase });
        return task;
    }
}
