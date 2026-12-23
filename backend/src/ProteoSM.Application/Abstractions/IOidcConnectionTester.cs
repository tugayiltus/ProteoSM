using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Abstractions;

/// <summary>
/// <paramref name="SecretConfirmed"/> is false when the provider accepted the test but gave no proof that the client
/// secret is right; the admin sees that as a note.
/// </summary>
public sealed record OidcTestResult(bool Ok, string? ErrorCode, bool SecretConfirmed);

/// <summary>Checks the settings of an OpenID Connect provider, Microsoft Entra included, against the real server (ADR-0063).</summary>
public interface IOidcConnectionTester
{
    Task<OidcTestResult> TestAsync(OidcProviderSettings settings, string clientSecret, CancellationToken cancellationToken);
}
