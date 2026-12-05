using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using ProteoSM.Application.Abstractions;

namespace ProteoSM.Infrastructure.Security;

internal sealed partial class MonitoringSecretProtector(IDataProtectionProvider provider, ILogger<MonitoringSecretProtector> logger) : IMonitoringSecretProtector
{
    public const string Purpose = "ProteoSM.MonitoringSecret";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string secret) => _protector.Protect(secret);

    public string? TryUnprotect(string protectedSecret)
    {
        try
        {
            return _protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException exception)
        {
            // The message names the missing key, never the protected value.
            LogUnprotectFailed(logger, exception.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A stored monitoring secret could not be decrypted; the data protection key ring is missing or changed: {Reason}")]
    private static partial void LogUnprotectFailed(ILogger logger, string reason);
}
