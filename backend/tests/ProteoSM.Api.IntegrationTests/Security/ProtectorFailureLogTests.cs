using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using ProteoSM.Infrastructure.Security;

namespace ProteoSM.Api.IntegrationTests.Security;

/// <summary>
/// A stored secret that no longer decrypts (lost or replaced key ring) must leave a warning for the operator,
/// without the secret itself in the log.
/// </summary>
public sealed class ProtectorFailureLogTests
{
    private const string Secret = "stored-secret-value";

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    // Two ephemeral providers have different keys: a value from one does not decrypt with the other.
    private static IDataProtectionProvider NewKeyRing() => new EphemeralDataProtectionProvider();

    [Fact]
    public void A_monitoring_secret_from_another_key_ring_logs_a_warning_without_the_secret()
    {
        var logger = new CapturingLogger<MonitoringSecretProtector>();
        var stored = new MonitoringSecretProtector(NewKeyRing(), logger).Protect(Secret);

        Assert.Null(new MonitoringSecretProtector(NewKeyRing(), logger).TryUnprotect(stored));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain(Secret, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(stored, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_licence_key_from_another_key_ring_logs_a_warning_without_the_key()
    {
        var logger = new CapturingLogger<LicenceKeyProtector>();
        var stored = new LicenceKeyProtector(NewKeyRing(), logger).Protect(Secret);

        Assert.Null(new LicenceKeyProtector(NewKeyRing(), logger).TryUnprotect(stored));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain(Secret, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_from_the_same_key_ring_logs_nothing()
    {
        var logger = new CapturingLogger<MonitoringSecretProtector>();
        var protector = new MonitoringSecretProtector(NewKeyRing(), logger);

        Assert.Equal(Secret, protector.TryUnprotect(protector.Protect(Secret)));
        Assert.Empty(logger.Entries);
    }
}
