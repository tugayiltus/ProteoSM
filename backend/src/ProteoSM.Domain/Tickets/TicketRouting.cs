namespace ProteoSM.Domain.Tickets;

/// <summary>What creation knows about a requested service and its owner team.</summary>
public sealed record ServiceRoutingFacts(bool ServiceActive, Guid OwnerTeamId, bool TeamActive, bool TeamHasActiveMember);

/// <summary>Why a ticket with a requested service went to the default intake team.</summary>
public enum RoutingFallbackReason
{
    ServiceMissing,
    ServiceInactive,
    TeamInactive,
    TeamEmpty,
}

/// <summary>The owner team, or no team and the reason to use the default intake team.</summary>
public sealed record RoutingDecision(Guid? TeamId, RoutingFallbackReason? FallbackReason);

/// <summary>Service-based routing at creation: the owner team takes the ticket only when it can work on it.</summary>
public static class TicketRouting
{
    public static RoutingDecision Decide(ServiceRoutingFacts? facts) => facts switch
    {
        null => new(null, RoutingFallbackReason.ServiceMissing),
        { ServiceActive: false } => new(null, RoutingFallbackReason.ServiceInactive),
        { TeamActive: false } => new(null, RoutingFallbackReason.TeamInactive),
        { TeamHasActiveMember: false } => new(null, RoutingFallbackReason.TeamEmpty),
        _ => new(facts.OwnerTeamId, null),
    };
}
