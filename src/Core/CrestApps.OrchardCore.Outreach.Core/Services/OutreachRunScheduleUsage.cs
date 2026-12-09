using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Outreach.Core.Services;

/// <summary>
/// Says which outreach runs that are still sending keep to a business hours schedule (their sending hours), so the
/// schedule is not deleted from under them. A finished or canceled run is only a record and does not count.
/// </summary>
internal sealed class OutreachRunScheduleUsage : IBusinessHoursScheduleUsageProvider
{
    private readonly IOutreachRunStore _runs;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutreachRunScheduleUsage"/> class.
    /// </summary>
    /// <param name="runs">The outreach runs.</param>
    public OutreachRunScheduleUsage(IOutreachRunStore runs)
    {
        _runs = runs;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        return (await _runs.GetAllAsync(cancellationToken))
            .Where(run => run.Status is OutreachRunStatus.Queued or OutreachRunStatus.Running &&
                string.Equals(run.SendingHoursScheduleId, scheduleId, StringComparison.OrdinalIgnoreCase))
            .Select(run => $"Outreach run '{run.Name}' sends within it.")
            .ToList();
    }
}
