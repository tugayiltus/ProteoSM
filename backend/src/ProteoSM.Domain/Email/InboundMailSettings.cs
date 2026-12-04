using System.Globalization;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Domain.Email;

/// <summary>
/// The one row that holds the shared mailbox the Worker reads over IMAP (ADR-0056). The reader runs only while the
/// settings are enabled, and enabling needs a passing connection test of the current values. The password is stored only
/// in protected form, and a login always uses an encrypted connection.
/// </summary>
public sealed class InboundMailSettings
{
    public static readonly Guid SingletonId = new("00000000-0000-7000-8000-00000000e3a2");
    public const int HostMaxLength = EmailSettings.HostMaxLength;
    public const int UserNameMaxLength = User.EmailMaxLength;
    public const int PasswordMaxLength = EmailSettings.PasswordMaxLength;
    public const int FolderMaxLength = 200;
    public const int MinPort = EmailSettings.MinPort;
    public const int MaxPort = EmailSettings.MaxPort;
    public const int ImapsPort = 993;
    public const int StartTlsPort = 143;
    public const string DefaultFolder = "INBOX";
    public const int LastTestErrorCodeMaxLength = EmailSettings.LastTestErrorCodeMaxLength;

    public Guid Id { get; private init; }
    /// <summary>Optimistic concurrency token, mapped to <c>xmin</c> (ADR-0002).</summary>
    public uint Version { get; private set; }
    public string Host { get; private set; } = string.Empty;
    public int Port { get; private set; }
    public EmailSecurity Security { get; private set; }
    public string UserName { get; private set; } = string.Empty;
    public string? PasswordProtected { get; private set; }
    public string Folder { get; private set; } = DefaultFolder;
    public string? TestedFingerprint { get; private set; }
    public bool IsEnabled { get; private set; }
    public DateTimeOffset? LastTestedAt { get; private set; }
    public bool? LastTestSucceeded { get; private set; }
    public string? LastTestErrorCode { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>A connection test needs a server, a login and a password.</summary>
    public bool IsConfigured => Host.Length > 0 && UserName.Length > 0 && PasswordProtected is not null;

    /// <summary>True while the current values are the ones that passed the last successful test.</summary>
    public bool IsTested => TestedFingerprint is not null && TestedFingerprint == Fingerprint();

    public static InboundMailSettings CreateDefault(DateTimeOffset now) => new()
    {
        Id = SingletonId,
        Port = ImapsPort,
        Security = EmailSecurity.SslTls,
        UpdatedAt = now,
    };

    public static int DefaultPort(EmailSecurity security) => security == EmailSecurity.StartTls ? StartTlsPort : ImapsPort;

    /// <summary>A null <paramref name="protectedPassword"/> keeps the stored one. A blank folder means the inbox.</summary>
    public void Update(string host, int port, EmailSecurity security, string userName, string? protectedPassword, string? folder, DateTimeOffset now)
    {
        if (security == EmailSecurity.None)
        {
            throw new DomainException(ErrorCodes.InboundMailPlainText, "The mailbox login needs an encrypted connection.");
        }

        Host = host.Trim();
        Port = port;
        Security = security;
        UserName = userName.Trim();
        PasswordProtected = protectedPassword ?? PasswordProtected;
        Folder = string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder.Trim();
        UpdatedAt = now;
    }

    /// <summary>SHA-256 over every value, the protected password included, so any change needs a new test.</summary>
    public string Fingerprint() => SettingsFingerprint.Compute(
        Host,
        Port.ToString(CultureInfo.InvariantCulture),
        Security.ToString(),
        UserName,
        PasswordProtected ?? string.Empty,
        Folder);

    /// <summary>A failed test clears the tested mark only while the reader is off: it must never stop a working reader.</summary>
    public void RecordTest(bool succeeded, string? errorCode, DateTimeOffset now)
    {
        if (errorCode?.Length > LastTestErrorCodeMaxLength)
        {
            throw new ArgumentException("The error code is too long.", nameof(errorCode));
        }

        LastTestedAt = now;
        LastTestSucceeded = succeeded;
        LastTestErrorCode = succeeded ? null : errorCode;
        if (succeeded)
        {
            TestedFingerprint = Fingerprint();
        }
        else if (!IsEnabled)
        {
            TestedFingerprint = null;
        }
    }

    public void Enable(DateTimeOffset now)
    {
        if (!IsTested)
        {
            throw new DomainException(ErrorCodes.InboundMailNotTested, "The current mailbox settings have not passed a connection test.");
        }

        IsEnabled = true;
        UpdatedAt = now;
    }

    public void Disable(DateTimeOffset now)
    {
        IsEnabled = false;
        UpdatedAt = now;
    }
}
