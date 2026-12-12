using CrestApps.Core;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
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

/// <summary>
/// Approved Workforce time off: whole days, or the hours of a partial day.
/// </summary>
public sealed class WorkforceTimeOffCapacitySource : ICapacityInputSource
{
    private const int MaxRequests = 5000;

    private readonly ITimeOffRequestService _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkforceTimeOffCapacitySource"/> class.
    /// </summary>
    /// <param name="requests">The time-off requests.</param>
    public WorkforceTimeOffCapacitySource(ITimeOffRequestService requests)
    {
        _requests = requests;
    }

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    public async Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var people = context.People.ToDictionary(person => person.StaffMemberId, StringComparer.Ordinal);

        if (people.Count == 0)
        {
            return;
        }

        var (_, requests) = await _requests.PageAsync(new TimeOffRequestQuery
        {
            Status = TimeOffRequestStatus.Approved,
            From = context.From.AddDays(-1),
            To = context.To.AddDays(1),
        }, 0, MaxRequests, cancellationToken);

        foreach (var request in requests)
        {
            if (string.IsNullOrEmpty(request.WorkerId) || !people.TryGetValue(request.WorkerId, out var person))
            {
                continue;
            }

            if (request.IsPartialDay)
            {
                var zone = string.IsNullOrEmpty(request.TimeZoneId) ? person.Input.TimeZoneId : request.TimeZoneId;

                for (var date = request.StartDate; date <= request.EndDate; date = date.AddDays(1))
                {
                    person.Input.Absences.Add(new CapacityAbsence
                    {
                        StartUtc = CalendarTime.ToUtc(date.ToDateTime(request.StartTime.Value), zone),
                        EndUtc = CalendarTime.ToUtc(date.ToDateTime(request.EndTime.Value), zone),
                    });
                }
            }
            else
            {
                person.Input.TimeOff.Add(new CapacityDateRange(request.StartDate, request.EndDate));
            }
        }
    }
}

/// <summary>
/// The holidays of each person: the closed dates of their Business Hours schedule.
/// </summary>
public sealed class HolidayCapacitySource : ICapacityInputSource
{
    private readonly IEnumerable<IHoursScheduleSource> _schedules;

    /// <summary>
    /// Initializes a new instance of the <see cref="HolidayCapacitySource"/> class.
    /// </summary>
    /// <param name="schedules">The Business Hours schedules.</param>
    public HolidayCapacitySource(IEnumerable<IHoursScheduleSource> schedules)
    {
        _schedules = schedules;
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
                found[person.HolidayScheduleId] = schedule = await FindAsync(person.HolidayScheduleId, cancellationToken);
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

    private async Task<HoursSchedule> FindAsync(string scheduleId, CancellationToken cancellationToken)
    {
        foreach (var source in _schedules)
        {
            if (await source.FindAsync(scheduleId, cancellationToken) is { } schedule)
            {
                return schedule;
            }
        }

        return null;
    }
}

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
