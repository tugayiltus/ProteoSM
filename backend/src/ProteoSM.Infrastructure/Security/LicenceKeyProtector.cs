using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using ProteoSM.Application.Abstractions;

namespace ProteoSM.Infrastructure.Security;

internal sealed partial class LicenceKeyProtector(IDataProtectionProvider provider, ILogger<LicenceKeyProtector> logger) : ILicenceKeyProtector
{
    public const string Purpose = "ProteoSM.LicenceKey";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string key) => _protector.Protect(key);

    public string? TryUnprotect(string protectedKey)
    {
        try
        {
            return _protector.Unprotect(protectedKey);
        }
        catch (CryptographicException exception)
        {
            // The message names the missing key, never the protected value.
            LogUnprotectFailed(logger, exception.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A stored licence key could not be decrypted; the data protection key ring is missing or changed: {Reason}")]
    private static partial void LogUnprotectFailed(ILogger logger, string reason);
}
