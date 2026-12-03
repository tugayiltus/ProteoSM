using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Catalog;

/// <summary>Employee-facing shortcut to one request type, optionally tied to a service (ADR-0048).</summary>
public sealed class ServiceOption : Entity
{
    public const int TitleMaxLength = 150;
    public const int SummaryMaxLength = 300;
    public const int MaxSortOrder = 999;

    private ServiceOption()
    {
    }

    public string Title { get; private set; } = string.Empty;
    public string NormalizedTitle { get; private set; } = string.Empty;
    public string? Summary { get; private set; }
    public Guid RequestTypeId { get; private set; }
    public Guid? ServiceId { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    public static ServiceOption Create(string title, string? summary, Guid requestTypeId, Guid? serviceId, int sortOrder)
    {
        var option = new ServiceOption { IsActive = true };
        option.Update(title, summary, requestTypeId, serviceId, sortOrder);
        return option;
    }

    public void Update(string title, string? summary, Guid requestTypeId, Guid? serviceId, int sortOrder)
    {
        Title = title.Trim();
        NormalizedTitle = TurkishText.ToSearchKey(title);
        Summary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
        RequestTypeId = requestTypeId;
        ServiceId = serviceId;
        SortOrder = sortOrder;
    }

    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
