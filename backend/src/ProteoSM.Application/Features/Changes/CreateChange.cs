using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Changes;

/// <summary>Plan field limits shared by create and edit.</summary>
internal sealed class ChangeDraftValidator : AbstractValidator<ChangeDraft>
{
    public ChangeDraftValidator()
    {
        RuleFor(d => d.Title).NotEmpty().MaximumLength(ChangeRequest.TitleMaxLength);
        RuleFor(d => d.Justification).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.AffectedService).MaximumLength(ChangeRequest.AffectedServiceMaxLength);
        RuleFor(d => d.Risk).IsInEnum();
        RuleFor(d => d.Impact).IsInEnum();
        RuleFor(d => d.ImplementationPlan).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.VerificationPlan).MaximumLength(ChangeRequest.TextMaxLength);
        RuleFor(d => d.BackoutPlan).MaximumLength(ChangeRequest.TextMaxLength);
    }
}

/// <param name="TemplateId">The template the form copied; its tasks and service are added on the server (ADR-0055).</param>
public sealed record CreateChangeCommand(ChangeDraft Draft, Guid OwnerTeamId, Guid OwnerId, IReadOnlyList<Guid> AssetIds, Guid? TemplateId = null);

internal sealed class CreateChangeValidator : AbstractValidator<CreateChangeCommand>
{
    public CreateChangeValidator()
    {
        RuleFor(c => c.Draft).NotNull();
        RuleFor(c => c.OwnerTeamId).NotEmpty();
        RuleFor(c => c.OwnerId).NotEmpty();
        RuleFor(c => c.AssetIds).NotNull();
    }
}

/// <summary>
/// IT staff open a change for a team they belong to (admins for any team). The owner must be an active IT member of
/// that team. The change starts as a draft (ADR-0032). From an active template it also gets the template's tasks as
/// open tasks of the owner team and the template's service when that is active (ADR-0055).
/// </summary>
public sealed class CreateChangeHandler(
    IAppDbContext db, IValidator<CreateChangeCommand> validator, IValidator<ChangeDraft> draftValidator, ITicketNumberGenerator numbers,
    ChangeScope scope, ChangeWork work, ChangeTaskFactory taskFactory, IAuditLog audit, ICompanyClock companyClock, TimeProvider clock)
{
    public async Task<ChangeDetail> HandleAsync(CreateChangeCommand command, CancellationToken cancellationToken)
    {
        var viewer = await scope.StaffViewerAsync(cancellationToken);
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        await draftValidator.ValidateAndThrowAsync(command.Draft, cancellationToken);
        if (!viewer.IsAdmin && !viewer.TeamIds.Contains(command.OwnerTeamId))
        {
            throw new NotFoundException(AuditEntityTypes.Team);
        }

        await Features.Tasks.TaskRules.EnsureActiveTeamAsync(db, command.OwnerTeamId, cancellationToken);
        await EnsureOwnerInTeamAsync(db, command.OwnerTeamId, command.OwnerId, cancellationToken);
        var assetIds = await ChangeAssetLinks.ResolveAsync(db, command.AssetIds, cancellationToken);
        var template = await LoadTemplateAsync(db, command.TemplateId, cancellationToken);

        ChangeRequest? change = null;
        await db.RunInTransactionAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var number = ChangeNumber.Format(companyClock.YearOf(now), await numbers.NextAsync(ChangeNumber.CounterKind, companyClock.YearOf(now), ct));
            change = ChangeRequest.Create(number, command.Draft, command.OwnerTeamId, command.OwnerId, viewer.UserId, now);
            db.ChangeRequests.Add(change);
            await ChangeAssetLinks.SyncAsync(db, change, assetIds, now, ct);
            if (template is not null)
            {
                await ApplyTemplateAsync(change, template, viewer.UserId, now, ct);
            }

            ChangeHistory.Record(db, change, ChangeEventKind.Created, viewer.UserId, now, new { change.OwnerTeamId, change.OwnerId, AssetIds = assetIds, change.TemplateId });
            audit.Record(AuditActions.ChangeCreated, AuditEntityTypes.Change, change.Id, newValues: new { change.Number, change.OwnerTeamId, change.OwnerId, AssetIds = assetIds, change.TemplateId, change.TemplateRevision });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
        return await work.DetailAsync(change!.Id, viewer, cancellationToken);
    }

    private static async Task<ChangeTemplate?> LoadTemplateAsync(IAppDbContext db, Guid? templateId, CancellationToken cancellationToken)
    {
        if (templateId is not { } id)
        {
            return null;
        }

        var template = await db.ChangeTemplates.AsNoTracking().Include(t => t.Tasks).SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.ChangeTemplate);
        return template.IsActive
            ? template
            : throw new DomainException(ErrorCodes.ChangeTemplateInactive, "The template is no longer offered.");
    }

    private async Task ApplyTemplateAsync(ChangeRequest change, ChangeTemplate template, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        change.MarkFromTemplate(template.Id, template.Revision);
        if (template.ServiceId is { } serviceId && await db.Services.AnyAsync(s => s.Id == serviceId && s.IsActive, cancellationToken))
        {
            change.SetService(serviceId, now);
        }

        foreach (var task in template.Tasks.OrderBy(t => t.Position))
        {
            await taskFactory.AddAsync(task.Title, change.OwnerTeamId, change.Id, task.Phase, actorId, now, cancellationToken);
        }
    }

    internal static async Task EnsureOwnerInTeamAsync(IAppDbContext db, Guid teamId, Guid ownerId, CancellationToken cancellationToken)
    {
        var member = await (
            from m in db.TeamMemberships
            join u in db.Users on m.UserId equals u.Id
            where m.TeamId == teamId && u.Id == ownerId && u.IsActive && u.Role != UserRole.Employee
            select m).AnyAsync(cancellationToken);
        if (!member)
        {
            throw new DomainException(ErrorCodes.ChangeOwnerNotInTeam, "The owner is not an active member of the owner team.");
        }
    }
}
