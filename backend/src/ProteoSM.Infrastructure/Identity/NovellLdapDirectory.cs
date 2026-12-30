using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using Microsoft.Extensions.Logging;
using Novell.Directory.Ldap;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Infrastructure.Email;
using ProteoSM.Infrastructure.Net;

namespace ProteoSM.Infrastructure.Identity;

/// <summary>
/// LDAP directories over LDAPS or StartTLS with a managed client, so the Linux image needs no native LDAP library
/// (ADR-0063). Finds users with the service account; checks a password by binding as the found entry. Certificates are
/// validated by the platform; a plain connection is never opened. Another server of the provider is asked only when one
/// cannot be reached, never after a password was sent.
/// </summary>
internal sealed partial class NovellLdapDirectory(LdapServerSelector selector, ILogger<NovellLdapDirectory> logger) : ILdapDirectory
{
    private const string ObjectGuid = "objectGUID";
    private const string UserPrincipalName = "userPrincipalName";
    private const string ActiveDirectoryUserClass = "user";
    private const string PersonClass = "person";

    /// <summary>Result codes that say "this server", not "this request", failed.</summary>
    private static readonly int[] ServerDownCodes =
        [LdapException.ConnectError, LdapException.ServerDown, LdapException.LdapTimeout, LdapException.Unavailable, LdapException.Busy];

    /// <summary>The platform did not accept the server certificate. Not a reason to ask another server: it can be an attack.</summary>
    private sealed class CertificateInvalidException(LdapServerAddress server, Exception inner)
        : Exception($"The certificate of LDAP server {server.Host}:{server.Port} is not valid.", inner);

    public async Task<LdapEntryMatch> FindAsync(LdapConnectionSettings settings, string identifier, CancellationToken cancellationToken)
    {
        try
        {
            return await selector.RunAsync(settings.ProviderId, settings.Servers, server => FindOnAsync(server, settings, identifier, cancellationToken));
        }
        catch (Exception e) when (e is LdapServerDownException or CertificateInvalidException or LdapException)
        {
            return new LdapEntryMatch(Failure(e), null, null);
        }
    }

    public async Task<LdapStatus> CheckPasswordAsync(LdapConnectionSettings settings, string distinguishedName, string password, CancellationToken cancellationToken)
    {
        try
        {
            // Only connecting may move on to another server: once sent, the password goes to no second one.
            using var user = await selector.RunAsync(settings.ProviderId, settings.Servers, server => ConnectAsync(server, settings, cancellationToken));
            using var timeout = Timeout(settings, cancellationToken);
            await user.BindAsync(distinguishedName, password, timeout.Token);
            return LdapStatus.Ok;
        }
        catch (LdapException e) when (e.ResultCode == LdapException.InvalidCredentials)
        {
            return LdapStatus.InvalidCredentials;
        }
        catch (Exception e) when (e is LdapServerDownException or CertificateInvalidException or LdapException || IsTimeout(e, cancellationToken))
        {
            return Failure(e);
        }
    }

    public async Task<LdapTestResult> TestAsync(LdapConnectionSettings settings, CancellationToken cancellationToken)
    {
        // Every server must work: a broken replica would otherwise show up only during an outage of the first one.
        var results = await Task.WhenAll(settings.Servers.Select(server => TestOnAsync(server, settings, cancellationToken)));
        return Array.Find(results, r => !r.Ok) ?? new LdapTestResult(true, null);
    }

    private async Task<LdapTestResult> TestOnAsync(LdapServerAddress server, LdapConnectionSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            using var service = await ConnectAsync(server, settings, cancellationToken);
            using var timeout = Timeout(settings, cancellationToken);
            await service.BindAsync(settings.BindDn, settings.BindPassword, timeout.Token);
            var results = await service.SearchAsync(settings.BaseDn, LdapConnection.ScopeBase, "(objectClass=*)", [], false, timeout.Token);
            await results.HasMoreAsync(timeout.Token);
            return new LdapTestResult(true, null);
        }
        catch (LdapException e) when (e.ResultCode == LdapException.InvalidCredentials)
        {
            return new LdapTestResult(false, ErrorCodes.AuthLdapBindFailed);
        }
        catch (LdapException e) when (e.ResultCode == LdapException.NoSuchObject)
        {
            return new LdapTestResult(false, ErrorCodes.AuthLdapBaseDnNotFound);
        }
        catch (Exception e) when (e is LdapServerDownException or CertificateInvalidException or LdapException || IsTimeout(e, cancellationToken))
        {
            return new LdapTestResult(false, Failure(e) == LdapStatus.CertificateInvalid ? ErrorCodes.AuthLdapCertificateInvalid : ErrorCodes.AuthDirectoryUnavailable);
        }
    }

    private static async Task<LdapEntryMatch> FindOnAsync(LdapServerAddress server, LdapConnectionSettings settings, string identifier, CancellationToken cancellationToken)
    {
        using var service = await ConnectAsync(server, settings, cancellationToken);
        using var timeout = Timeout(settings, cancellationToken);
        try
        {
            await service.BindAsync(settings.BindDn, settings.BindPassword, timeout.Token);
            var entry = await FindUserAsync(service, settings, identifier, timeout.Token);
            return entry is not null && ToPerson(entry, settings.Attributes) is { } person
                ? new LdapEntryMatch(LdapStatus.Ok, entry.Dn, person)
                : new LdapEntryMatch(LdapStatus.NotFound, null, null);
        }
        catch (Exception e) when ((e is LdapException ldap && ServerDownCodes.Contains(ldap.ResultCode)) || IsTimeout(e, cancellationToken))
        {
            throw new LdapServerDownException(server, e);
        }
    }

    private LdapStatus Failure(Exception e)
    {
        LogUnavailable(logger, (e as LdapException ?? e.InnerException as LdapException)?.ResultCode ?? 0, e.Message);
        return e is CertificateInvalidException ? LdapStatus.CertificateInvalid : LdapStatus.Unavailable;
    }

    private static CancellationTokenSource Timeout(LdapConnectionSettings settings, CancellationToken callerToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        timeout.CancelAfter(settings.Timeout);
        return timeout;
    }

    /// <summary>Our own time limit ran out (not the caller giving up), or the connect attempt timed out on the socket.</summary>
    private static bool IsTimeout(Exception e, CancellationToken callerToken) =>
        (e is OperationCanceledException && !callerToken.IsCancellationRequested) || e is TimeoutException;

    private static async Task<LdapConnection> ConnectAsync(LdapServerAddress server, LdapConnectionSettings settings, CancellationToken cancellationToken)
    {
        // The client's own filter below looks only at the addresses of a name, never at an address typed as the host.
        if (IPAddress.TryParse(server.Host, out var typedAddress) && !OutboundTargetPolicy.IsAllowed(typedAddress))
        {
            throw new LdapServerDownException(server, new IOException("Connections to this address are not allowed."));
        }

        // The platform's verdict stays as it is; it is only noted, because the client reports it like any lost connection.
        var certificateRefused = false;
        var options = new LdapConnectionOptions()
            .ConfigureIpAddressFilter(OutboundTargetPolicy.IsAllowed)
            .ConfigureRemoteCertificateValidationCallback((_, _, _, errors) =>
            {
                certificateRefused = errors != SslPolicyErrors.None;
                return !certificateRefused;
            });
        if (settings.Security == LdapSecurity.Ldaps)
        {
            options.UseSsl();
        }

        var connection = new LdapConnection(options) { ConnectionTimeout = (int)settings.Timeout.TotalMilliseconds };
        // The client waits for answers without looking at the cancellation token; only this limit ends a bind or a
        // search on a server that went silent.
        var constraints = connection.Constraints;
        constraints.TimeLimit = connection.ConnectionTimeout;
        connection.Constraints = constraints;
        using var timeout = Timeout(settings, cancellationToken);
        try
        {
            await connection.ConnectAsync(server.Host, server.Port, timeout.Token);
            if (settings.Security == LdapSecurity.StartTls)
            {
                // For StartTLS not even that limit works: the wait blocks its thread until the server closes the connection.
                await Task.Run(() => connection.StartTlsAsync(timeout.Token), timeout.Token).WaitAsync(timeout.Token);
            }

            return connection;
        }
        catch (Exception e)
        {
            // Not awaited: closing also waits for the silent server.
            _ = Task.Run(connection.Dispose, CancellationToken.None);
            if (certificateRefused)
            {
                throw new CertificateInvalidException(server, e);
            }

            // The client reports a name with only refused addresses as an ArgumentException.
            if (e is LdapException or SocketException or IOException or AuthenticationException or ArgumentException || IsTimeout(e, cancellationToken))
            {
                throw new LdapServerDownException(server, e);
            }

            throw;
        }
    }

    private static bool IsActiveDirectory(LdapAttributeMap attributes) => string.Equals(attributes.UniqueId, ObjectGuid, StringComparison.OrdinalIgnoreCase);

    private static async Task<LdapEntry?> FindUserAsync(LdapConnection connection, LdapConnectionSettings settings, string identifier, CancellationToken cancellationToken)
    {
        var map = settings.Attributes;
        string[] attributes = [map.UniqueId, map.FirstName, map.LastName, map.Email, UserPrincipalName];
        var results = await connection.SearchAsync(settings.BaseDn, LdapConnection.ScopeSub, UserFilter(settings, identifier), attributes, false, cancellationToken);
        var entries = new List<LdapEntry>();
        while (await results.HasMoreAsync(cancellationToken))
        {
            try
            {
                entries.Add(await results.NextAsync(cancellationToken));
            }
            catch (LdapReferralException)
            {
                // A search at the domain root also returns references to other naming contexts (DomainDnsZones,
                // ForestDnsZones, Configuration); users never live there, so they are skipped, not followed.
            }
        }

        // Two entries for one name would make the sign-in ambiguous; treat it as no match.
        return entries.Count == 1 ? entries[0] : null;
    }

    /// <summary>In Active Directory contacts are persons too, so only <c>user</c> counts there; other directories have no such class.</summary>
    internal static string UserFilter(LdapConnectionSettings settings, string identifier)
    {
        var value = Escape(identifier);
        var map = settings.Attributes;
        var (personClass, principalName) = IsActiveDirectory(map) ? (ActiveDirectoryUserClass, $"({UserPrincipalName}={value})") : (PersonClass, string.Empty);
        return $"(&(objectClass={personClass})(|({map.Username}={value}){principalName}({map.Email}={value})){settings.UserFilter})";
    }

    private static LdapPerson? ToPerson(LdapEntry entry, LdapAttributeMap map)
    {
        var attributes = entry.GetAttributeSet();
        var uniqueId = UniqueId(attributes, map);
        var email = Value(attributes, map.Email) ?? (IsActiveDirectory(map) ? Value(attributes, UserPrincipalName) : null);
        return uniqueId is null || email is null
            ? null
            : new LdapPerson(uniqueId, email, Value(attributes, map.FirstName) ?? string.Empty, Value(attributes, map.LastName) ?? string.Empty);
    }

    /// <summary>An attribute with several values cannot tell which one stays, so it identifies no one.</summary>
    private static string? UniqueId(LdapAttributeSet attributes, LdapAttributeMap map)
    {
        if (!attributes.TryGetValue(map.UniqueId, out var attribute) || attribute.StringValueArray.Length != 1)
        {
            return null;
        }

        return IsActiveDirectory(map) ? new Guid(attribute.ByteValue).ToString() : Value(attributes, map.UniqueId);
    }

    private static string? Value(LdapAttributeSet attributes, string name) =>
        attributes.TryGetValue(name, out var attribute) && !string.IsNullOrWhiteSpace(attribute.StringValue) ? attribute.StringValue : null;

    /// <summary>RFC 4515 escaping, so a typed name cannot change the search filter.</summary>
    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            builder.Append(c switch
            {
                '\\' => @"\5c",
                '*' => @"\2a",
                '(' => @"\28",
                ')' => @"\29",
                '\0' => @"\00",
                _ => c.ToString(),
            });
        }

        return builder.ToString();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "LDAP directory unavailable ({ResultCode}): {Reason}")]
    private static partial void LogUnavailable(ILogger logger, int resultCode, string reason);
}
