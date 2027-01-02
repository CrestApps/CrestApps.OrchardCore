using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// The holidays of each person: the closed dates of their Business Hours schedule.
/// </summary>
public sealed class HolidayCapacitySource : ICapacityInputSource
{
    private readonly IOpenHoursService _openHours;

    /// <summary>
    /// Initializes a new instance of the <see cref="HolidayCapacitySource"/> class.
    /// </summary>
    /// <param name="openHours">The Business Hours schedules.</param>
    public HolidayCapacitySource(IOpenHoursService openHours)
    {
        _openHours = openHours;
    }

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    public async Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var found = new Dictionary<string, HoursSchedule>(StringComparer.Ordinal);

        foreach (var person in context.People.Where(person => !string.IsNullOrEmpty(person.HolidayScheduleId)))
        {
            if (!found.TryGetValue(person.HolidayScheduleId, out var schedule))
            {
                found[person.HolidayScheduleId] = schedule = await _openHours.FindScheduleAsync(person.HolidayScheduleId, cancellationToken);
            }

            foreach (var exception in schedule?.DateExceptions ?? [])
            {
                if (exception.Closed)
                {
                    person.Input.Holidays.Add(exception.Date);
                }
            }
        }
    }
}
