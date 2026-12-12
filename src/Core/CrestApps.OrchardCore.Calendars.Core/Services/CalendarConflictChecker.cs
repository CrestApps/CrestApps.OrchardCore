using System.Globalization;
using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.Extensions.Localization;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;

namespace CrestApps.OrchardCore.Calendars.Core.Services;

/// <summary>
/// Checks that an event doesn't push a calendar that limits overlapping events over its capacity, at any of its occurrences in
/// the next year. Each booking takes its places (<see cref="CalendarEvent.CapacityUnits"/>). For a resource calendar with
/// parts, bookings of its parts count toward it, and a booking of a calendar it is a part of takes all of it.
/// </summary>
public sealed class CalendarConflictChecker
{
    private const int MaxCheckedOccurrences = 500;
    private const int HorizonDays = 366;

    private readonly ICalendarQueryService _queryService;
    private readonly ICalendarEventStore _eventStore;
    private readonly ICalendarTypeManager _typeManager;
    private readonly CalendarHierarchy _hierarchy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarConflictChecker"/> class.
    /// </summary>
    /// <param name="queryService">The occurrence query service.</param>
    /// <param name="eventStore">The event store.</param>
    /// <param name="typeManager">The calendar type manager.</param>
    /// <param name="hierarchy">The links between resource calendars and their parts.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CalendarConflictChecker(
        ICalendarQueryService queryService,
        ICalendarEventStore eventStore,
        ICalendarTypeManager typeManager,
        CalendarHierarchy hierarchy,
        IStringLocalizer<CalendarConflictChecker> stringLocalizer)
    {
        _queryService = queryService;
        _eventStore = eventStore;
        _typeManager = typeManager;
        _hierarchy = hierarchy;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks an event against calendars that limit overlapping events.
    /// </summary>
    /// <param name="calendarEvent">The event, with its UTC times computed.</param>
    /// <param name="targets">The calendars whose limit the event counts toward.</param>
    /// <returns>An error per calendar the event would overfill, empty when it fits.</returns>
    public async Task<IReadOnlyList<CalendarError>> CheckAsync(CalendarEvent calendarEvent, IEnumerable<Calendar> targets)
    {
        ArgumentNullException.ThrowIfNull(calendarEvent);
        ArgumentNullException.ThrowIfNull(targets);

        var targetList = targets.Where(target => target.ConflictPolicy == CalendarConflictPolicy.LimitConcurrent).ToList();

        if (targetList.Count == 0 || calendarEvent.Status == CalendarEventStatus.Cancelled)
        {
            return [];
        }

        var horizon = calendarEvent.StartUtc.AddDays(HorizonDays);
        var overridden = new HashSet<DateTime>();

        if (calendarEvent.SeriesId is null && CalendarEventExpander.TryGetRule(calendarEvent, out _))
        {
            foreach (var item in await _eventStore.ListOverridesAsync([calendarEvent.ItemId]))
            {
                if (item.OriginalStartUtc.HasValue)
                {
                    overridden.Add(item.OriginalStartUtc.Value);
                }
            }
        }

        var occurrences = CalendarEventExpander.Expand(calendarEvent, calendarEvent.StartUtc, horizon, overridden, MaxCheckedOccurrences).ToList();

        if (occurrences.Count == 0)
        {
            return [];
        }

        var fromUtc = occurrences.Min(occurrence => occurrence.StartUtc);
        var toUtc = occurrences.Max(occurrence => occurrence.EndUtc);

        if (toUtc <= fromUtc)
        {
            toUtc = fromUtc.AddMinutes(1);
        }

        var errors = new List<CalendarError>();
        var relatives = await _hierarchy.GetRelativesAsync(targetList);

        foreach (var target in targetList)
        {
            var demand = GetUnits(calendarEvent, target, countOwnCalendar: true);

            if (demand > target.Capacity)
            {
                errors.Add(new CalendarError(
                    nameof(CalendarEvent.CapacityUnits),
                    S["{0} has room for {1} at a time, and the event takes {2}.", target.Name, target.Capacity, demand],
                    CalendarError.ConflictCode));

                continue;
            }

            var family = relatives.TryGetValue(target.ItemId, out var found) ? found : CalendarRelatives.None;
            var calendarIds = family.All.Select(calendar => calendar.ItemId).Prepend(target.ItemId).ToList();

            var existing = await _queryService.GetOccurrencesAsync(new CalendarOccurrenceQuery
            {
                CalendarIds = calendarIds,
                ResourceCalendarIds = calendarIds,
                FromUtc = fromUtc,
                ToUtc = toUtc,
            });

            var counted = new List<CountedOccurrence>();

            foreach (var occurrence in existing)
            {
                if (!IsSelf(occurrence, calendarEvent) && TryCount(occurrence, target, family, out var counting))
                {
                    counted.Add(counting);
                }
            }

            foreach (var occurrence in occurrences)
            {
                if (GetPeak(counted, occurrence.StartUtc, occurrence.EndUtc) + demand > target.Capacity)
                {
                    var local = CalendarTime.ToLocal(occurrence.StartUtc, target.TimeZoneId ?? calendarEvent.TimeZoneId).ToString("g", CultureInfo.CurrentCulture);
                    var blocker = counted.FirstOrDefault(item => item.Relative is not null && item.Occurrence.StartUtc < occurrence.EndUtc && item.Occurrence.EndUtc > occurrence.StartUtc);

                    errors.Add(new CalendarError(
                        nameof(CalendarEvent.Start),
                        blocker is not null
                            ? S["{0} isn't free at {1}: {2} is booked then.", target.Name, local, blocker.Relative.Name]
                            : target.Capacity == 1
                                ? S["{0} is already booked at {1}.", target.Name, local]
                                : S["{0} is already full at {1}.", target.Name, local],
                        CalendarError.ConflictCode));

                    break;
                }
            }
        }

        return errors;
    }

    // How much of the target an existing booking takes: all of it when the booking is on a calendar the target is a part of,
    // otherwise its places on the target and on each part of the target.
    private bool TryCount(CalendarOccurrence occurrence, Calendar target, CalendarRelatives family, out CountedOccurrence counted)
    {
        counted = null;

        if (occurrence.Event.Status == CalendarEventStatus.Cancelled)
        {
            return false;
        }

        foreach (var ancestor in family.Ancestors)
        {
            if (GetUnits(occurrence.Event, ancestor, countOwnCalendar: CountsOnOwnCalendar(occurrence.Event, ancestor)) > 0)
            {
                counted = new CountedOccurrence(occurrence, target.Capacity, ancestor);

                return true;
            }
        }

        var units = GetUnits(occurrence.Event, target, countOwnCalendar: CountsOnOwnCalendar(occurrence.Event, target));
        Calendar relative = null;

        foreach (var descendant in family.Descendants)
        {
            var descendantUnits = GetUnits(occurrence.Event, descendant, countOwnCalendar: CountsOnOwnCalendar(occurrence.Event, descendant));

            if (descendantUnits > 0)
            {
                units += descendantUnits;
                relative ??= descendant;
            }
        }

        if (units == 0)
        {
            return false;
        }

        counted = new CountedOccurrence(occurrence, units, relative);

        return true;
    }

    // An event on a calendar takes its places there when it is busy and its type counts toward the calendar's limit.
    private bool CountsOnOwnCalendar(CalendarEvent calendarEvent, Calendar calendar)
    {
        return calendarEvent.Transparency == CalendarTransparency.Busy &&
            (_typeManager.FindEventType(calendar.Type, calendarEvent.EventType)?.CountsTowardCapacity ?? true);
    }

    // The places an event takes of a calendar: on its own calendar, or as the calendar's resource attendee; 0 when it doesn't
    // book the calendar.
    private static int GetUnits(CalendarEvent calendarEvent, Calendar calendar, bool countOwnCalendar)
    {
        if (string.Equals(calendarEvent.CalendarId, calendar.ItemId, StringComparison.Ordinal))
        {
            return countOwnCalendar ? Math.Max(1, calendarEvent.CapacityUnits) : 0;
        }

        var attendee = calendarEvent.Attendees.FirstOrDefault(attendee => attendee.ResourceCalendarId == calendar.ItemId && attendee.Response != CalendarAttendeeResponse.Declined);

        return attendee?.GetCapacityUnits(calendarEvent) ?? 0;
    }

    private static bool IsSelf(CalendarOccurrence occurrence, CalendarEvent calendarEvent)
    {
        var other = occurrence.Event;

        if (string.Equals(other.ItemId, calendarEvent.ItemId, StringComparison.Ordinal))
        {
            return true;
        }

        // Editing a series: its overrides are part of it.
        if (string.Equals(other.SeriesId, calendarEvent.ItemId, StringComparison.Ordinal))
        {
            return true;
        }

        // Changing one occurrence: the occurrence it replaces doesn't count against it.
        return calendarEvent.SeriesId is not null &&
            string.Equals(occurrence.SeriesId, calendarEvent.SeriesId, StringComparison.Ordinal) &&
            occurrence.OriginalStartUtc == calendarEvent.OriginalStartUtc;
    }

    private static int GetPeak(IReadOnlyList<CountedOccurrence> occurrences, DateTime startUtc, DateTime endUtc)
    {
        var points = new List<(DateTime Time, int Delta)>();

        foreach (var counted in occurrences)
        {
            var occurrence = counted.Occurrence;

            if (occurrence.StartUtc < endUtc && occurrence.EndUtc > startUtc)
            {
                points.Add((occurrence.StartUtc < startUtc ? startUtc : occurrence.StartUtc, counted.Units));
                points.Add((occurrence.EndUtc > endUtc ? endUtc : occurrence.EndUtc, -counted.Units));
            }
        }

        var current = 0;
        var peak = 0;

        // Ends sort before starts at the same moment, so back-to-back events don't overlap.
        foreach (var point in points.OrderBy(point => point.Time).ThenBy(point => point.Delta))
        {
            current += point.Delta;
            peak = Math.Max(peak, current);
        }

        return peak;
    }

    // An existing booking, the places it takes of the calendar being checked, and the calendar above or below that it is on.
    private sealed record CountedOccurrence(CalendarOccurrence Occurrence, int Units, Calendar Relative);
}
