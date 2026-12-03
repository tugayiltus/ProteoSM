using ProteoSM.Domain.Common;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Sla;

/// <summary>A read-only copy of one policy version, what SLA instances are started from (ADR-0018).</summary>
public sealed record SlaPolicySnapshot(Guid VersionId, IReadOnlyList<SlaTarget> Targets, IReadOnlyList<SlaPauseRule> PauseRules)
{
    /// <summary>
    /// The target for a ticket, most specific first (ADR-0050): the request type's override, then the service's target,
    /// then the base target for the kind and priority.
    /// </summary>
    public SlaTarget TargetFor(TicketKind kind, Priority priority, Guid? requestTypeId, SlaMetric metric, Guid? serviceId = null)
    {
        SlaTarget? baseTarget = null;
        SlaTarget? serviceTarget = null;
        foreach (var target in Targets)
        {
            if (target.Kind != kind || target.Priority != priority || target.Metric != metric)
            {
                continue;
            }

            if (requestTypeId is not null && target.RequestTypeId == requestTypeId)
            {
                return target;
            }

            if (serviceId is not null && target.ServiceId == serviceId)
            {
                serviceTarget = target;
            }
            else if (target.Rule == SlaTargetRule.Default)
            {
                baseTarget = target;
            }
        }

        return serviceTarget ?? baseTarget ?? throw new DomainException(ErrorCodes.SlaTargetMissing, "The policy has no target for this ticket.");
    }
}
