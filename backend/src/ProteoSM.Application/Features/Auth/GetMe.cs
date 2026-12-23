using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Auth;

public sealed record MeDto(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    UserRole Role,
    bool MustChangePassword,
    string? DepartmentName,
    string? LocationName,
    bool HasLocalPassword);

public sealed class GetMeHandler(IAppDbContext db, SignInRouting routing, ICurrentActor actor)
{
    public async Task<MeDto> HandleAsync(CancellationToken cancellationToken)
    {
        var userId = actor.UserId ?? throw new AuthenticationFailedException();

        var me = await (
            from user in db.Users.AsNoTracking()
            where user.Id == userId
            join department in db.Departments on user.DepartmentId equals (Guid?)department.Id into departments
            from department in departments.DefaultIfEmpty()
            join location in db.Locations on user.LocationId equals (Guid?)location.Id into locations
            from location in locations.DefaultIfEmpty()
            select new MeDto(
                user.Id,
                user.FirstName,
                user.LastName,
                user.Email,
                user.Role,
                user.MustChangePassword,
                department == null ? null : department.Name,
                location == null ? null : location.Name,
                user.PasswordHash != string.Empty))
            .SingleOrDefaultAsync(cancellationToken);

        if (me is null)
        {
            throw new NotFoundException(AuditEntityTypes.User);
        }

        // A password that cannot sign in is not worth changing.
        return me with { HasLocalPassword = me.HasLocalPassword && await routing.UsesLocalPasswordAsync(me.Email, me.Role, cancellationToken) };
    }
}
