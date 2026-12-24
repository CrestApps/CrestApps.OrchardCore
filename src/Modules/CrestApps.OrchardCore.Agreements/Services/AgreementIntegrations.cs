using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.BusinessHours.Services;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Tells coverage time windows whether work starts inside a Business Hours schedule's open hours.
/// </summary>
internal sealed class BusinessHoursTimeWindow : IAgreementTimeWindow
{
    private readonly IOpenHoursService _openHours;

    public BusinessHoursTimeWindow(IOpenHoursService openHours)
    {
        _openHours = openHours;
    }

    public Task<bool?> IsInsideAsync(string scheduleId, DateTime utc, CancellationToken cancellationToken = default)
        => _openHours.IsOpenAsync(scheduleId, utc, cancellationToken: cancellationToken);
}
