using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// Absences from the calendars: events of a type that marks an absence (out of office, time off) on a person's own
/// calendar, or that they attend and haven't declined. An all-day event takes the whole of each of its dates; any other
/// takes its time.
/// </summary>
public sealed class CalendarAbsenceCapacitySource : ICapacityInputSource
{
    private readonly ICalendarService _calendars;
    private readonly ICalendarQueryService _queries;
    private readonly ICalendarTypeManager _types;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarAbsenceCapacitySource"/> class.
    /// </summary>
    public CalendarAbsenceCapacitySource(ICalendarService calendars, ICalendarQueryService queries, ICalendarTypeManager types)
    {
        _calendars = calendars;
        _queries = queries;
        _types = types;
    }

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    public async Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var byUser = context.People
            .Where(person => !string.IsNullOrEmpty(person.UserId))
            .GroupBy(person => person.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        if (byUser.Count == 0)
        {
            return;
        }

        var seen = new HashSet<(string UserId, string EventId, DateTime StartUtc)>();
        var owned = (await _calendars.ListAsync(new CalendarListQuery { OwnerIds = [.. byUser.Keys] }, cancellationToken))
            .Where(calendar => calendar.OwnerKind == CalendarOwnerKind.User && byUser.ContainsKey(calendar.OwnerId ?? string.Empty))
            .ToDictionary(calendar => calendar.ItemId, StringComparer.Ordinal);

        if (owned.Count > 0)
        {
            foreach (var occurrence in await _queries.GetOccurrencesAsync(new CalendarOccurrenceQuery { CalendarIds = [.. owned.Keys], FromUtc = context.FromUtc, ToUtc = context.ToUtc }, cancellationToken))
            {
                if (owned.TryGetValue(occurrence.Event.CalendarId, out var calendar) && MarksAbsence(calendar, occurrence.Event))
                {
                    Add(byUser[calendar.OwnerId], calendar.OwnerId, occurrence, seen);
                }
            }
        }

        var attended = await _queries.GetOccurrencesAsync(new CalendarOccurrenceQuery { AttendeeUserIds = [.. byUser.Keys], FromUtc = context.FromUtc, ToUtc = context.ToUtc }, cancellationToken);

        if (attended.Count == 0)
        {
            return;
        }

        var calendars = (await _calendars.GetAsync(attended.Select(occurrence => occurrence.Event.CalendarId).Distinct(StringComparer.Ordinal), cancellationToken))
            .ToDictionary(calendar => calendar.ItemId, StringComparer.Ordinal);

        foreach (var occurrence in attended)
        {
            if (!calendars.TryGetValue(occurrence.Event.CalendarId, out var calendar) || !MarksAbsence(calendar, occurrence.Event))
            {
                continue;
            }

            foreach (var attendee in occurrence.Event.Attendees ?? [])
            {
                if (attendee?.UserId is { } userId && attendee.Response != CalendarAttendeeResponse.Declined && byUser.TryGetValue(userId, out var people))
                {
                    Add(people, userId, occurrence, seen);
                }
            }
        }
    }

    private bool MarksAbsence(Calendar calendar, CalendarEvent calendarEvent)
        => calendarEvent.Status != CalendarEventStatus.Cancelled
            && _types.FindEventType(calendar.Type, calendarEvent.EventType)?.MarksAbsence == true;

    private static void Add(List<CapacityPerson> people, string userId, CalendarOccurrence occurrence, HashSet<(string, string, DateTime)> seen)
    {
        if (!seen.Add((userId, occurrence.Event.ItemId, occurrence.StartUtc)))
        {
            return;
        }

        foreach (var person in people)
        {
            if (occurrence.Event.AllDay)
            {
                var first = DateOnly.FromDateTime(occurrence.Start);
                var last = DateOnly.FromDateTime(occurrence.End > occurrence.Start ? occurrence.End.AddTicks(-1) : occurrence.Start);

                for (var date = first; date <= last; date = date.AddDays(1))
                {
                    person.Input.Absences.Add(new CapacityAbsence { Date = date });
                }
            }
            else if (occurrence.EndUtc > occurrence.StartUtc)
            {
                person.Input.Absences.Add(new CapacityAbsence { StartUtc = occurrence.StartUtc, EndUtc = occurrence.EndUtc });
            }
        }
    }
}
