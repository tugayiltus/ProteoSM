using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Tests;

public sealed class TicketRoutingTests
{
    private static readonly Guid OwnerTeam = Guid.NewGuid();

    [Fact]
    public void Routes_to_the_owner_team_when_service_and_team_can_take_the_ticket()
    {
        var decision = TicketRouting.Decide(new ServiceRoutingFacts(true, OwnerTeam, true, true));

        Assert.Equal(OwnerTeam, decision.TeamId);
        Assert.Null(decision.FallbackReason);
    }

    [Fact]
    public void Falls_back_when_the_service_is_missing()
    {
        var decision = TicketRouting.Decide(null);

        Assert.Null(decision.TeamId);
        Assert.Equal(RoutingFallbackReason.ServiceMissing, decision.FallbackReason);
    }

    [Theory]
    [InlineData(false, true, true, RoutingFallbackReason.ServiceInactive)]
    [InlineData(true, false, true, RoutingFallbackReason.TeamInactive)]
    [InlineData(true, true, false, RoutingFallbackReason.TeamEmpty)]
    [InlineData(false, false, false, RoutingFallbackReason.ServiceInactive)]
    [InlineData(true, false, false, RoutingFallbackReason.TeamInactive)]
    public void Falls_back_with_the_first_failing_reason(bool serviceActive, bool teamActive, bool teamHasActiveMember, RoutingFallbackReason expected)
    {
        var decision = TicketRouting.Decide(new ServiceRoutingFacts(serviceActive, OwnerTeam, teamActive, teamHasActiveMember));

        Assert.Null(decision.TeamId);
        Assert.Equal(expected, decision.FallbackReason);
    }
}
