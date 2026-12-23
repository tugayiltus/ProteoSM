using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary><paramref name="SecretConfirmed"/> is false when the provider gave no proof that the client secret is right.</summary>
public sealed record AuthProviderTestResult(bool Ok, string? ErrorCode, bool SecretConfirmed);

/// <summary>Checks the settings of a provider against the real server; shared by the test button and by saves of an enabled provider.</summary>
public sealed class AuthProviderTester(IAuthSecretProtector secrets, ILdapDirectory ldap, IOidcConnectionTester oidc)
{
    public async Task<AuthProviderTestResult> TestAsync(AuthProvider provider, CancellationToken cancellationToken)
    {
        if (provider.Ldap is { } directory)
        {
            if (LdapConnectionSettings.From(directory, secrets) is not { } connection)
            {
                return new AuthProviderTestResult(false, ErrorCodes.AuthLdapBindFailed, SecretConfirmed: false);
            }

            var (ok, errorCode) = await ldap.TestAsync(connection, cancellationToken);
            return new AuthProviderTestResult(ok, errorCode, SecretConfirmed: ok);
        }

        var client = provider.Oidc ?? throw new InvalidOperationException($"Provider {provider.Id} has nothing to test.");
        if (client.ClientSecretProtected is not { } secret)
        {
            return new AuthProviderTestResult(false, provider.Type == AuthProviderType.Entra ? ErrorCodes.AuthEntraSecretInvalid : ErrorCodes.AuthOidcClientInvalid, SecretConfirmed: false);
        }

        var result = await oidc.TestAsync(client, secrets.Unprotect(secret), cancellationToken);
        return new AuthProviderTestResult(result.Ok, result.ErrorCode, result.SecretConfirmed);
    }
}
