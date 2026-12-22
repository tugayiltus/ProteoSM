using System.Collections.Concurrent;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Infrastructure.Identity;

/// <summary>One server could not be reached or dropped the connection; another server of the same provider may answer.</summary>
internal sealed class LdapServerDownException(LdapServerAddress server, Exception inner)
    : Exception($"LDAP server {server.Host}:{server.Port} is not reachable: {inner.Message}", inner);

/// <summary>
/// Asks the servers of one provider in their order until one answers (ADR-0063). Only <see cref="LdapServerDownException"/>
/// moves on to the next server; every other outcome is the answer of the directory. A server that failed goes to the end
/// of the order for <see cref="SkipDuration"/>, so sign-ins do not wait for it while another one works.
/// </summary>
internal sealed class LdapServerSelector(TimeProvider clock)
{
    public static readonly TimeSpan SkipDuration = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<(Guid ProviderId, LdapServerAddress Server), DateTimeOffset> _skippedUntil = new();

    public async Task<T> RunAsync<T>(Guid providerId, IReadOnlyList<LdapServerAddress> servers, Func<LdapServerAddress, Task<T>> attempt)
    {
        var now = clock.GetUtcNow();
        LdapServerDownException? lastFailure = null;
        foreach (var server in servers.OrderBy(s => _skippedUntil.TryGetValue((providerId, s), out var until) && until > now))
        {
            try
            {
                var result = await attempt(server);
                _skippedUntil.TryRemove((providerId, server), out _);
                return result;
            }
            catch (LdapServerDownException failure)
            {
                _skippedUntil[(providerId, server)] = clock.GetUtcNow() + SkipDuration;
                lastFailure = failure;
            }
        }

        throw lastFailure ?? throw new InvalidOperationException("The LDAP provider has no server.");
    }
}
