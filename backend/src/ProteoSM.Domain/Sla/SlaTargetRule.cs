namespace ProteoSM.Domain.Sla;

/// <summary>Which kind of target a timer uses (ADR-0050): request type wins over service, service over the default.</summary>
public enum SlaTargetRule
{
    Default,
    RequestType,
    Service,
}
