using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// Says which activity loads keep to a business hours schedule (the hours their automated calls and texts are placed
/// in), so the schedule is not deleted from under them. A load that finished loading has handed its schedule to the
/// activities it made, which are screened when they are placed, so only a load that is new or still loading counts.
/// </summary>
internal sealed class ActivityBatchScheduleUsage : IBusinessHoursScheduleUsageProvider
{
    private readonly ICatalog<OmnichannelActivityBatch> _batches;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityBatchScheduleUsage"/> class.
    /// </summary>
    /// <param name="batches">The activity loads.</param>
    public ActivityBatchScheduleUsage(ICatalog<OmnichannelActivityBatch> batches)
    {
        _batches = batches;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        return (await _batches.GetAllAsync(cancellationToken))
            .Where(batch => batch.Status is not OmnichannelActivityBatchStatus.Loaded &&
                string.Equals(batch.BusinessHoursCalendarId, scheduleId, StringComparison.OrdinalIgnoreCase))
            .Select(batch => $"Activity load '{batch.DisplayText}' places its calls and texts within it.")
            .ToList();
    }
}
