using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Catalog;

/// <summary>Admin view of an employee-facing service option (ADR-0048).</summary>
public sealed record ServiceOptionItem(
    Guid Id, string Title, string? Summary, Guid RequestTypeId, string RequestTypeName, bool RequestTypeActive,
    Guid? ServiceId, string? ServiceName, int SortOrder, bool IsActive, uint Version);

public sealed record CreateServiceOptionCommand(string Title, string? Summary, Guid RequestTypeId, Guid? ServiceId, int SortOrder);

public sealed record UpdateServiceOptionCommand(Guid Id, uint Version, string Title, string? Summary, Guid RequestTypeId, Guid? ServiceId, int SortOrder);

public sealed record SetServiceOptionActiveCommand(Guid Id, uint Version, bool IsActive);

internal sealed class CreateServiceOptionValidator : AbstractValidator<CreateServiceOptionCommand>
{
    public CreateServiceOptionValidator()
    {
        RuleFor(c => c.Title).NotEmpty().MaximumLength(ServiceOption.TitleMaxLength);
        RuleFor(c => c.Summary).MaximumLength(ServiceOption.SummaryMaxLength);
        RuleFor(c => c.RequestTypeId).NotEmpty();
        RuleFor(c => c.SortOrder).InclusiveBetween(0, ServiceOption.MaxSortOrder);
    }
}

internal sealed class UpdateServiceOptionValidator : AbstractValidator<UpdateServiceOptionCommand>
{
    public UpdateServiceOptionValidator()
    {
        RuleFor(c => c.Title).NotEmpty().MaximumLength(ServiceOption.TitleMaxLength);
        RuleFor(c => c.Summary).MaximumLength(ServiceOption.SummaryMaxLength);
        RuleFor(c => c.RequestTypeId).NotEmpty();
        RuleFor(c => c.SortOrder).InclusiveBetween(0, ServiceOption.MaxSortOrder);
    }
}

internal static class ServiceOptionRules
{
    public const string TitleTakenMessage = "Another service option uses this title.";
    private const string InactiveReferenceMessage = "The request type or service is inactive or missing.";

    public static async Task EnsureTitleFreeAsync(IAppDbContext db, string title, Guid? exceptId, CancellationToken cancellationToken)
    {
        var key = TurkishText.ToSearchKey(title);
        if (await db.ServiceOptions.AnyAsync(o => o.NormalizedTitle == key && o.Id != exceptId, cancellationToken))
        {
            throw new DomainException(ErrorCodes.ServiceOptionTitleTaken, TitleTakenMessage);
        }
    }

    /// <summary>A new reference must be active; a kept reference may be inactive, so the admin can still edit the option.</summary>
    public static async Task EnsureReferencesActiveAsync(IAppDbContext db, Guid requestTypeId, Guid? serviceId, ServiceOption? current, CancellationToken cancellationToken)
    {
        var typeActive = requestTypeId == current?.RequestTypeId || await db.RequestTypes.AnyAsync(r => r.Id == requestTypeId && r.IsActive, cancellationToken);
        var serviceActive = serviceId is null || serviceId == current?.ServiceId || await db.Services.AnyAsync(s => s.Id == serviceId && s.IsActive, cancellationToken);
        if (!typeActive || !serviceActive)
        {
            throw new DomainException(ErrorCodes.ReferenceInactive, InactiveReferenceMessage);
        }
    }

    public static async Task<ServiceOptionItem> ItemAsync(IAppDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await ListAsync(db, id, cancellationToken)).Single();

    public static async Task<IReadOnlyList<ServiceOptionItem>> ListAsync(IAppDbContext db, Guid? id, CancellationToken cancellationToken) =>
        await (from o in db.ServiceOptions.AsNoTracking()
               where id == null || o.Id == id
               join t in db.RequestTypes on o.RequestTypeId equals t.Id
               join s in db.Services on o.ServiceId equals s.Id into services
               from s in services.DefaultIfEmpty()
               orderby o.SortOrder, o.NormalizedTitle
               select new ServiceOptionItem(o.Id, o.Title, o.Summary, o.RequestTypeId, t.Name, t.IsActive,
                   o.ServiceId, s == null ? null : s.Name, o.SortOrder, o.IsActive, o.Version))
            .ToListAsync(cancellationToken);

    public static object Snapshot(ServiceOption o) => new { o.Title, o.Summary, o.RequestTypeId, o.ServiceId, o.SortOrder };
}

public sealed class ListServiceOptionsHandler(IAppDbContext db)
{
    public Task<IReadOnlyList<ServiceOptionItem>> HandleAsync(CancellationToken cancellationToken) =>
        ServiceOptionRules.ListAsync(db, null, cancellationToken);
}

public sealed class CreateServiceOptionHandler(IAppDbContext db, IValidator<CreateServiceOptionCommand> validator, IAuditLog audit)
{
    public async Task<ServiceOptionItem> HandleAsync(CreateServiceOptionCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        await ServiceOptionRules.EnsureReferencesActiveAsync(db, command.RequestTypeId, command.ServiceId, null, cancellationToken);
        await ServiceOptionRules.EnsureTitleFreeAsync(db, command.Title, null, cancellationToken);
        var option = ServiceOption.Create(command.Title, command.Summary, command.RequestTypeId, command.ServiceId, command.SortOrder);
        db.ServiceOptions.Add(option);
        audit.Record(AuditActions.ServiceOptionCreated, AuditEntityTypes.ServiceOption, option.Id, newValues: ServiceOptionRules.Snapshot(option));
        await db.SaveTranslatingDuplicateAsync(ErrorCodes.ServiceOptionTitleTaken, ServiceOptionRules.TitleTakenMessage, cancellationToken);
        return await ServiceOptionRules.ItemAsync(db, option.Id, cancellationToken);
    }
}

public sealed class UpdateServiceOptionHandler(IAppDbContext db, IValidator<UpdateServiceOptionCommand> validator, IAuditLog audit)
{
    public async Task<ServiceOptionItem> HandleAsync(UpdateServiceOptionCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var option = await db.ServiceOptions.SingleOrDefaultAsync(o => o.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.ServiceOption);
        db.SetExpectedVersion(option, command.Version);
        await ServiceOptionRules.EnsureReferencesActiveAsync(db, command.RequestTypeId, command.ServiceId, option, cancellationToken);
        await ServiceOptionRules.EnsureTitleFreeAsync(db, command.Title, option.Id, cancellationToken);
        var before = ServiceOptionRules.Snapshot(option);
        option.Update(command.Title, command.Summary, command.RequestTypeId, command.ServiceId, command.SortOrder);
        audit.Record(AuditActions.ServiceOptionUpdated, AuditEntityTypes.ServiceOption, option.Id, before, ServiceOptionRules.Snapshot(option));
        await db.SaveTranslatingDuplicateAsync(ErrorCodes.ServiceOptionTitleTaken, ServiceOptionRules.TitleTakenMessage, cancellationToken);
        return await ServiceOptionRules.ItemAsync(db, option.Id, cancellationToken);
    }
}

public sealed class SetServiceOptionActiveHandler(IAppDbContext db, IAuditLog audit)
{
    public async Task<ServiceOptionItem> HandleAsync(SetServiceOptionActiveCommand command, CancellationToken cancellationToken)
    {
        var option = await db.ServiceOptions.SingleOrDefaultAsync(o => o.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.ServiceOption);
        if (option.IsActive != command.IsActive)
        {
            db.SetExpectedVersion(option, command.Version);
            if (command.IsActive)
            {
                option.Reactivate();
            }
            else
            {
                option.Deactivate();
            }

            audit.Record(command.IsActive ? AuditActions.ServiceOptionReactivated : AuditActions.ServiceOptionDeactivated, AuditEntityTypes.ServiceOption, option.Id);
            await db.SaveChangesAsync(cancellationToken);
        }

        return await ServiceOptionRules.ItemAsync(db, option.Id, cancellationToken);
    }
}
