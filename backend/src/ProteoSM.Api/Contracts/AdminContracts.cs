using ProteoSM.Application.Features.Users;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.Contracts;

public sealed record VersionRequest(uint Version);

/// <summary>Body of <c>POST /admin/users/{id}/reset-password</c>; <c>{}</c> means <see cref="CredentialDelivery.EmailLink"/> (spec §4 default).</summary>
public sealed record ResetUserPasswordRequest(CredentialDelivery Delivery = CredentialDelivery.EmailLink);

public sealed record UpdateUserRequest(
    uint Version,
    string FirstName,
    string LastName,
    string Email,
    UserRole Role,
    Guid? DepartmentId,
    Guid? LocationId);

public sealed record UpdateDepartmentRequest(uint Version, string Name, Guid? ApproverUserId);

public sealed record UpdateLocationRequest(uint Version, string Name, Guid? ParentId);

/// <summary><paramref name="EscalationUserId"/> replaces the team's escalation contact; null uses the global one.</summary>
public sealed record UpdateTeamRequest(uint Version, string Name, bool? IsDefaultIntake = null, Guid? EscalationUserId = null);

public sealed record AddTeamMemberRequest(Guid UserId);
