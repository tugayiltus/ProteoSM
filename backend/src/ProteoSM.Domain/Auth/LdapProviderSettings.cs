using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Auth;

public sealed record LdapServerAddress(string Host, int Port);

/// <summary>Which directory attribute holds each user field.</summary>
public sealed record LdapAttributeMap(string Username, string Email, string FirstName, string LastName, string UniqueId)
{
    public static readonly LdapAttributeMap ActiveDirectory = new("sAMAccountName", "mail", "givenName", "sn", "objectGUID");
}

/// <summary>New settings of an LDAP provider; a null password keeps the stored one.</summary>
public sealed record LdapProviderValues(
    IReadOnlyList<LdapServerAddress> Servers,
    LdapSecurity Security,
    string BaseDn,
    string BindDn,
    string? ProtectedBindPassword,
    string? UserFilter,
    LdapAttributeMap Attributes,
    int TimeoutSeconds);

/// <summary>The directory settings of one LDAP provider. Its servers are replicas of the same directory (ADR-0063).</summary>
public sealed class LdapProviderSettings
{
    public const int TextMaxLength = 512;
    public const int AttributeMaxLength = 100;

    // These can be renamed or given to another person, who would then sign in as the old one.
    private static readonly string[] ChangeableAttributes = ["mail", "uid", "cn", "sAMAccountName", "userPrincipalName"];

    private readonly List<LdapProviderServer> _servers = [];

    private LdapProviderSettings()
    {
    }

    public Guid ProviderId { get; private init; }
    public LdapSecurity Security { get; private set; }
    public string BaseDn { get; private set; } = string.Empty;
    public string BindDn { get; private set; } = string.Empty;
    public string? BindPasswordProtected { get; private set; }
    public string? UserFilter { get; private set; }
    public string UsernameAttribute { get; private set; } = string.Empty;
    public string EmailAttribute { get; private set; } = string.Empty;
    public string FirstNameAttribute { get; private set; } = string.Empty;
    public string LastNameAttribute { get; private set; } = string.Empty;
    public string UniqueIdAttribute { get; private set; } = string.Empty;
    public int TimeoutSeconds { get; private set; }
    public IReadOnlyList<LdapProviderServer> Servers => _servers;

    internal static LdapProviderSettings Create(Guid providerId, LdapProviderValues values)
    {
        var settings = new LdapProviderSettings { ProviderId = providerId };
        settings.Apply(values);
        return settings;
    }

    internal void Apply(LdapProviderValues values)
    {
        var uniqueId = values.Attributes.UniqueId.Trim();
        if (ChangeableAttributes.Contains(uniqueId, StringComparer.OrdinalIgnoreCase))
        {
            throw new DomainException(ErrorCodes.AuthLdapUniqueIdNotPermanent, "The unique id attribute must never change for a person.");
        }

        Security = values.Security;
        BaseDn = values.BaseDn.Trim();
        BindDn = values.BindDn.Trim();
        BindPasswordProtected = values.ProtectedBindPassword ?? BindPasswordProtected;
        UserFilter = string.IsNullOrWhiteSpace(values.UserFilter) ? null : values.UserFilter.Trim();
        UsernameAttribute = values.Attributes.Username.Trim();
        EmailAttribute = values.Attributes.Email.Trim();
        FirstNameAttribute = values.Attributes.FirstName.Trim();
        LastNameAttribute = values.Attributes.LastName.Trim();
        UniqueIdAttribute = uniqueId;
        TimeoutSeconds = values.TimeoutSeconds;
        ReplaceServers(values.Servers);
    }

    // Rows are changed in place: replacing them would insert a position before its old row is deleted.
    private void ReplaceServers(IReadOnlyList<LdapServerAddress> servers)
    {
        for (var position = 0; position < servers.Count; position++)
        {
            var existing = _servers.Find(s => s.Position == position);
            if (existing is null)
            {
                _servers.Add(LdapProviderServer.Create(ProviderId, position, servers[position]));
            }
            else
            {
                existing.MoveTo(servers[position]);
            }
        }

        _servers.RemoveAll(s => s.Position >= servers.Count);
    }
}

/// <summary>One server of an LDAP provider; position 0 is asked first.</summary>
public sealed class LdapProviderServer
{
    public const int HostMaxLength = 253;

    private LdapProviderServer()
    {
    }

    public Guid ProviderId { get; private init; }
    public int Position { get; private init; }
    public string Host { get; private set; } = string.Empty;
    public int Port { get; private set; }

    internal static LdapProviderServer Create(Guid providerId, int position, LdapServerAddress address)
    {
        var server = new LdapProviderServer { ProviderId = providerId, Position = position };
        server.MoveTo(address);
        return server;
    }

    internal void MoveTo(LdapServerAddress address)
    {
        Host = address.Host.Trim();
        Port = address.Port;
    }
}
