namespace ProteoSM.Application.Common;

/// <summary>Advisory lock keys for <see cref="Abstractions.IAppDbContext.RunSerializedAsync"/>; one key per cross-row rule.</summary>
public static class SerializationLocks
{
    /// <summary>Role changes and (de)activation of users: guards the "last active admin" rule.</summary>
    public const long AdminMembership = 7_001;

    /// <summary>Location moves: guards the "no cycles" rule.</summary>
    public const long LocationTree = 7_002;

    /// <summary>Asset lifecycle operations: gives each handover its transaction (close then open) and serializes them.</summary>
    public const long AssetLifecycle = 7_003;

    /// <summary>Commits of CSV import jobs, so one job cannot insert its rows twice.</summary>
    public const long AssetImport = 7_004;

    /// <summary>Moving the default intake flag between teams.</summary>
    public const long DefaultIntake = 7_005;

    /// <summary>Creating an SLA policy version: retires the current one and numbers the next, so exactly one stays current.</summary>
    public const long SlaPolicy = 7_006;

    /// <summary>Queuing a background export: guards the per-user cap on pending and running export jobs.</summary>
    public const long ExportQueue = 7_007;

    /// <summary>
    /// Renaming a brand or model: the catalog row and the asset name snapshots change in one transaction. Creating,
    /// editing and importing assets take it too, so an asset never keeps a name read before a concurrent rename.
    /// The import commit takes <see cref="AssetImport"/> first, then this one.
    /// </summary>
    public const long AssetCatalog = 7_008;

    /// <summary>Change state changes, approvals and change-task writes (ADR-0032): a close never races a task being completed.</summary>
    public const long ChangeWork = 7_009;

    /// <summary>Adding a ticket link to a change: two adds of one pair never reach the unique index together.</summary>
    public const long ChangeTicketLink = 7_010;

    /// <summary>Linking an incident or a change to a problem: two adds never reach the unique indexes together (ADR-0034).</summary>
    public const long ProblemLink = 7_011;

    /// <summary>Creating, renaming and activating a service: two writes never reach the unique name index together.</summary>
    public const long ServiceCatalog = 7_012;

    /// <summary>Licence seats: assignments, releases and quantity changes, so a licence never exceeds its quantity.</summary>
    public const long LicenceSeats = 7_013;

    /// <summary>Declaring an outage and linking an incident to one: one active outage per service, one outage per incident (ADR-0054).</summary>
    public const long OutageLink = 7_014;

    /// <summary>The first sign-in of an external identity: one new user per person, one link per permission (ADR-0063).</summary>
    public const long IdentityLink = 7_015;

    /// <summary>
    /// Changes of login providers: one default per domain, the order, and an admin with a local password when one closes.
    /// Those that check the admins take <see cref="AdminMembership"/> second (ADR-0063).
    /// </summary>
    public const long AuthProviders = 7_016;
}
