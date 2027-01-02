using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// The schedules a site can choose its own calling hours from: those of every feature that keeps schedules.
/// </summary>
public sealed class CallingScheduleChoices
{
    private readonly IEnumerable<IHoursScheduleSource> _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallingScheduleChoices"/> class.
    /// </summary>
    /// <param name="sources">The places schedules are kept.</param>
    public CallingScheduleChoices(IEnumerable<IHoursScheduleSource> sources)
    {
        _sources = sources;
    }

    /// <summary>
    /// Gets the schedules, by name.
    /// </summary>
    public async Task<IReadOnlyList<HoursScheduleOption>> GetAsync()
    {
        var schedules = new List<HoursScheduleOption>();

        foreach (var source in _sources)
        {
            schedules.AddRange(await source.ListAsync());
        }

        return [.. schedules.OrderBy(schedule => schedule.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
