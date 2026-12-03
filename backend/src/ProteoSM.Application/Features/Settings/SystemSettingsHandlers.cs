using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Sla;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Settings;

namespace ProteoSM.Application.Features.Settings;

/// <summary><paramref name="EscalationUserName"/> is shown also when the contact has become inactive.</summary>
public sealed record SystemSettingsDto(int LicenceNoticeDays, int WarrantyWindowDays, Guid? EscalationUserId, string? EscalationUserName, uint Version);

public sealed class GetSystemSettingsHandler(IAppDbContext db)
{
    public async Task<SystemSettingsDto> HandleAsync(CancellationToken cancellationToken)
    {
        var settings = await db.SystemSettings.AsNoTracking().SingleAsync(cancellationToken);
        return await SystemSettingsMapping.ToDtoAsync(db, settings, cancellationToken);
    }
}

internal static class SystemSettingsMapping
{
    public static async Task<SystemSettingsDto> ToDtoAsync(IAppDbContext db, SystemSettings s, CancellationToken cancellationToken) =>
        new(s.LicenceNoticeDays, s.WarrantyWindowDays, s.EscalationUserId, await EscalationContacts.NameAsync(db, s.EscalationUserId, cancellationToken), s.Version);
}

/// <summary>Replaces every setting; a null <paramref name="EscalationUserId"/> removes the global escalation contact.</summary>
public sealed record UpdateSystemSettingsCommand(int LicenceNoticeDays, int WarrantyWindowDays, uint Version, Guid? EscalationUserId = null);

internal sealed class UpdateSystemSettingsValidator : AbstractValidator<UpdateSystemSettingsCommand>
{
    public UpdateSystemSettingsValidator()
    {
        RuleFor(c => c.LicenceNoticeDays).InclusiveBetween(SystemSettings.MinDays, SystemSettings.MaxDays);
        RuleFor(c => c.WarrantyWindowDays).InclusiveBetween(SystemSettings.MinDays, SystemSettings.MaxDays);
    }
}

public sealed class UpdateSystemSettingsHandler(IAppDbContext db, IValidator<UpdateSystemSettingsCommand> validator, IAuditLog audit, TimeProvider clock)
{
    public async Task<SystemSettingsDto> HandleAsync(UpdateSystemSettingsCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var settings = await db.SystemSettings.SingleAsync(cancellationToken);
        db.SetExpectedVersion(settings, command.Version);
        await EscalationContacts.EnsureValidAsync(db, command.EscalationUserId, settings.EscalationUserId, cancellationToken);
        var before = AuditValues(settings);
        settings.Update(command.LicenceNoticeDays, command.WarrantyWindowDays, command.EscalationUserId, clock.GetUtcNow());
        audit.Record(AuditActions.SystemSettingsUpdated, AuditEntityTypes.SystemSettings, settings.Id, before, AuditValues(settings));
        await db.SaveChangesAsync(cancellationToken);
        return await SystemSettingsMapping.ToDtoAsync(db, settings, cancellationToken);
    }

    private static object AuditValues(SystemSettings s) => new { s.LicenceNoticeDays, s.WarrantyWindowDays, s.EscalationUserId };
}
