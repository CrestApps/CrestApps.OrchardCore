using CrestApps.Core;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// The published Workforce shifts of people whose working time comes from shifts: automatically when they have any in
/// the range, or always when their profile says so. Breaks and meals are taken off each shift.
/// </summary>
public sealed class WorkforceShiftCapacitySource : ICapacityInputSource
{
    private readonly IShiftService _shifts;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkforceShiftCapacitySource"/> class.
    /// </summary>
    /// <param name="shifts">The published shifts.</param>
    public WorkforceShiftCapacitySource(IShiftService shifts)
    {
        _shifts = shifts;
    }

    /// <inheritdoc/>
    public int Order => 10;

    /// <inheritdoc/>
    public async Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var person in context.People.Where(person => person.Source is CapacitySourceKind.Automatic or CapacitySourceKind.WorkforceShifts))
        {
            var shifts = (await _shifts.ListWorkerShiftsAsync(person.StaffMemberId, context.FromUtc, context.ToUtc, cancellationToken))
                .Where(shift => shift.Status != CalendarEventStatus.Cancelled && shift.EndUtc > shift.StartUtc)
                .Select(shift => CapacityShift.Utc(shift.StartUtc, shift.EndUtc, BreakMinutes(shift)))
                .ToList();

            if (shifts.Count == 0 && person.Source == CapacitySourceKind.Automatic)
            {
                continue;
            }

            person.Input.ContractMinutesPerDay = null;
            person.Input.ContractMinutesPerWeek = null;
            person.Input.ShiftPatterns = [];
            person.Input.Shifts = shifts;
        }
    }

    // The unpaid rests of a shift: its break and meal segments.
    private static int BreakMinutes(CalendarEvent shift)
        => shift.TryGet<ShiftData>(out var data) && data?.Segments is { } segments
            ? (int)segments
                .Where(segment => segment.Kind is ActivityKind.Break or ActivityKind.Meal && segment.EndUtc > segment.StartUtc)
                .Sum(segment => (segment.EndUtc - segment.StartUtc).TotalMinutes)
            : 0;
}
