using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Organization.Teams;

/// <summary>The edit form sends the escalation contact back, so the list carries it (ADR-0051).</summary>
public sealed record TeamItem(
    Guid Id,
    string Name,
    bool IsActive,
    bool IsDefaultIntake,
    int MemberCount,
    uint Version,
    Guid? EscalationUserId = null,
    string? EscalationUserName = null);

public sealed record TeamMemberItem(Guid UserId, string FirstName, string LastName, string Email, UserRole Role, bool IsActive);

/// <summary>A null <paramref name="EscalationUserId"/> uses the global escalation contact (ADR-0051).</summary>
public sealed record TeamDetail(
    Guid Id,
    string Name,
    bool IsActive,
    bool IsDefaultIntake,
    uint Version,
    IReadOnlyList<TeamMemberItem> Members,
    Guid? EscalationUserId = null,
    string? EscalationUserName = null);
