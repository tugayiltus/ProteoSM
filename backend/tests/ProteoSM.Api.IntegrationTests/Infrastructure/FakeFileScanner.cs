using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;

namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>Replaces the file scanner: every file is clean unless a test makes the scanner unavailable (ADR-0061).</summary>
public sealed class FakeFileScanner : IFileScanner
{
    public bool IsUnavailable { get; set; }

    public Task<bool> IsCleanAsync(string storageKey, CancellationToken cancellationToken) =>
        IsUnavailable ? throw new FileScanUnavailableException() : Task.FromResult(true);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(!IsUnavailable);
}
