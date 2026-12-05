using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Common.Paging;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Organization.Departments;

public sealed record ListDepartmentsQuery(string? Search, bool? IsActive, int Page, int PageSize);

public sealed class ListDepartmentsHandler(IAppDbContext db)
{
    public Task<PagedResult<DepartmentItem>> HandleAsync(ListDepartmentsQuery query, CancellationToken cancellationToken)
    {
        var departments = db.Departments.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var key = TurkishText.ToSearchKey(query.Search);
            departments = departments.Where(d => EF.Functions.Like(d.NormalizedName, LikePattern.Containing(key), LikePattern.EscapeText));
        }

        if (query.IsActive is { } isActive)
        {
            departments = departments.Where(d => d.IsActive == isActive);
        }

        return departments.ToItems(db).ToPagedResultAsync(new PageRequest(query.Page, query.PageSize), cancellationToken);
    }
}
