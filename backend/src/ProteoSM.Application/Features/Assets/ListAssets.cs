using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Common.Paging;
using ProteoSM.Domain.Assets;

namespace ProteoSM.Application.Features.Assets;

public sealed record ListAssetsQuery(string? Search, AssetType? Type, AssetStatus? Status, Guid? LocationId, int Page, int PageSize, Guid? ServiceId = null);

public sealed class ListAssetsHandler(IAppDbContext db)
{
    public Task<PagedResult<AssetItem>> HandleAsync(ListAssetsQuery query, CancellationToken cancellationToken)
    {
        var assets = db.Assets.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var code = LikePattern.Containing(Asset.NormalizeTag(query.Search));
            var text = LikePattern.Containing(query.Search.Trim().ToLowerInvariant());
            assets = assets.Where(a =>
                EF.Functions.Like(a.NormalizedAssetTag, code, LikePattern.EscapeText)
                || (a.NormalizedSerialNumber != null && EF.Functions.Like(a.NormalizedSerialNumber, code, LikePattern.EscapeText))
                || EF.Functions.Like(a.Model.ToLower(), text, LikePattern.EscapeText)
                || EF.Functions.Like(a.Brand.ToLower(), text, LikePattern.EscapeText));
        }

        if (query.Type is { } type)
        {
            assets = assets.Where(a => a.Type == type);
        }

        if (query.Status is { } status)
        {
            assets = assets.Where(a => a.Status == status);
        }

        if (query.LocationId is { } locationId)
        {
            assets = assets.Where(a => a.LocationId == locationId);
        }

        if (query.ServiceId is { } serviceId)
        {
            assets = assets.Where(a => db.ServiceAssets.Any(l => l.AssetId == a.Id && l.ServiceId == serviceId));
        }

        return assets.ToItems(db).ToPagedResultAsync(new PageRequest(query.Page, query.PageSize), cancellationToken);
    }
}
