using System.Security.Cryptography;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Email;

namespace ProteoSM.Application.Features.Email.Inbound;

/// <summary>The mailbox settings as the admin page shows them. The password is write-only: only <see cref="HasPassword"/> leaves the server.</summary>
public sealed record InboundMailSettingsDto(
    string Host,
    int Port,
    EmailSecurity Security,
    string UserName,
    bool HasPassword,
    string Folder,
    bool IsTested,
    bool IsEnabled,
    DateTimeOffset? LastTestedAt,
    bool? LastTestSucceeded,
    string? LastTestErrorCode,
    uint Version)
{
    public static InboundMailSettingsDto From(InboundMailSettings s) => new(
        s.Host, s.Port, s.Security, s.UserName, s.PasswordProtected is not null, s.Folder, s.IsTested, s.IsEnabled,
        s.LastTestedAt, s.LastTestSucceeded, s.LastTestErrorCode, s.Version);
}

/// <summary>A null or empty password keeps the stored one.</summary>
public sealed record UpdateInboundMailSettingsCommand(string Host, int Port, EmailSecurity Security, string UserName, string? Password, string? Folder, uint Version);

public sealed record SwitchInboundMailCommand(uint Version);

internal sealed class UpdateInboundMailSettingsValidator : AbstractValidator<UpdateInboundMailSettingsCommand>
{
    public UpdateInboundMailSettingsValidator()
    {
        RuleFor(c => c.Host).NotEmpty().MaximumLength(InboundMailSettings.HostMaxLength);
        RuleFor(c => c.Port).InclusiveBetween(InboundMailSettings.MinPort, InboundMailSettings.MaxPort);
        RuleFor(c => c.Security).IsInEnum()
            .Must(s => s != EmailSecurity.None).WithErrorCode(ErrorCodes.InboundMailPlainText);
        RuleFor(c => c.UserName).NotEmpty().MaximumLength(InboundMailSettings.UserNameMaxLength);
        RuleFor(c => c.Password).MaximumLength(InboundMailSettings.PasswordMaxLength);
        RuleFor(c => c.Folder).MaximumLength(InboundMailSettings.FolderMaxLength);
    }
}

public sealed class GetInboundMailSettingsHandler(IAppDbContext db)
{
    public async Task<InboundMailSettingsDto> HandleAsync(CancellationToken cancellationToken) =>
        InboundMailSettingsDto.From(await db.InboundMailSettings.AsNoTracking().SingleAsync(cancellationToken));
}

/// <summary>
/// Saves the mailbox settings. A new server or login needs the password again, so the stored password can never be sent
/// to a server the admin did not type it for (same rule as outgoing mail). Changed values need a new test before the
/// reader can be enabled; a running reader keeps running with the values it has until the admin turns it off.
/// </summary>
public sealed class UpdateInboundMailSettingsHandler(
    IAppDbContext db, IEmailSecretProtector secrets, IAuditLog audit, IValidator<UpdateInboundMailSettingsCommand> validator, TimeProvider clock)
{
    public async Task<InboundMailSettingsDto> HandleAsync(UpdateInboundMailSettingsCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var settings = await db.InboundMailSettings.SingleAsync(cancellationToken);
        db.SetExpectedVersion(settings, command.Version);
        var storedTarget = (settings.Host, settings.Port, settings.UserName);
        var passwordChanged = !string.IsNullOrEmpty(command.Password);
        settings.Update(command.Host, command.Port, command.Security, command.UserName,
            passwordChanged ? secrets.Protect(command.Password!) : null, command.Folder, clock.GetUtcNow());
        if (!passwordChanged && settings.PasswordProtected is not null && (settings.Host, settings.Port, settings.UserName) != storedTarget)
        {
            throw new ValidationException([new ValidationFailure(nameof(UpdateInboundMailSettingsCommand.Password), "A new server or login needs the password again.")
            {
                ErrorCode = ErrorCodes.InboundMailPasswordMissing,
            }]);
        }

        // The password never goes into the audit: only whether one was sent.
        audit.Record(AuditActions.InboundMailSettingsUpdated, AuditEntityTypes.InboundMailSettings, settings.Id, newValues: new
        {
            settings.Host,
            settings.Port,
            settings.Security,
            settings.UserName,
            settings.Folder,
            PasswordChanged = passwordChanged,
        });
        await db.SaveChangesAsync(cancellationToken);
        return InboundMailSettingsDto.From(await db.InboundMailSettings.AsNoTracking().SingleAsync(cancellationToken));
    }
}

/// <summary>Turns the stored settings into a connection. A password the key ring can no longer read counts as missing.</summary>
public sealed class InboundMailConnectionFactory(IEmailSecretProtector secrets)
{
    public ImapConnection? Create(InboundMailSettings settings)
    {
        if (!settings.IsConfigured)
        {
            return null;
        }

        try
        {
            return new ImapConnection(settings.Host, settings.Port, settings.Security, settings.UserName, secrets.Unprotect(settings.PasswordProtected!), settings.Folder);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>"Bağlantıyı dene": connects with the stored values. Only a passing test lets the reader be enabled.</summary>
public sealed class TestInboundMailSettingsHandler(
    IAppDbContext db, InboundMailConnectionFactory connections, IInboundMailbox mailbox, IAuditLog audit, TimeProvider clock)
{
    public async Task<EmailTestResult> HandleAsync(CancellationToken cancellationToken)
    {
        var settings = await db.InboundMailSettings.SingleAsync(cancellationToken);
        var result = await TestAsync(settings, cancellationToken);
        settings.RecordTest(result.Ok, result.ErrorCode, clock.GetUtcNow());
        audit.Record(AuditActions.InboundMailSettingsTested, AuditEntityTypes.InboundMailSettings, settings.Id, newValues: new { result.Ok, result.ErrorCode });
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task<EmailTestResult> TestAsync(InboundMailSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.IsConfigured)
        {
            return new EmailTestResult(false, ErrorCodes.InboundMailNotConfigured, null);
        }

        if (connections.Create(settings) is not { } connection)
        {
            return new EmailTestResult(false, ErrorCodes.InboundMailPasswordMissing, null);
        }

        var result = await mailbox.TestAsync(connection, cancellationToken);
        return result.Detail is null ? result : result with { Detail = SecretRedactor.Redact(result.Detail, connection.UserName, connection.Password) };
    }
}

/// <summary>"Kullanıma al" (needs a passing test of the current values) and "Durdur".</summary>
public sealed class SwitchInboundMailHandler(IAppDbContext db, IAuditLog audit, TimeProvider clock)
{
    public Task<InboundMailSettingsDto> EnableAsync(SwitchInboundMailCommand command, CancellationToken cancellationToken) =>
        SwitchAsync(command.Version, AuditActions.InboundMailEnabled, (s, now) => s.Enable(now), cancellationToken);

    public Task<InboundMailSettingsDto> DisableAsync(SwitchInboundMailCommand command, CancellationToken cancellationToken) =>
        SwitchAsync(command.Version, AuditActions.InboundMailDisabled, (s, now) => s.Disable(now), cancellationToken);

    private async Task<InboundMailSettingsDto> SwitchAsync(uint version, string action, Action<InboundMailSettings, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        var settings = await db.InboundMailSettings.SingleAsync(cancellationToken);
        db.SetExpectedVersion(settings, version);
        change(settings, clock.GetUtcNow());
        audit.Record(action, AuditEntityTypes.InboundMailSettings, settings.Id, newValues: new { settings.IsEnabled });
        await db.SaveChangesAsync(cancellationToken);
        return InboundMailSettingsDto.From(await db.InboundMailSettings.AsNoTracking().SingleAsync(cancellationToken));
    }
}
