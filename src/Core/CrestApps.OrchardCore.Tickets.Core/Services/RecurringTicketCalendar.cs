using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Tickets.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Works out the occurrences of a recurring ticket schedule: its RRULE from its first day and time of day, in its time
/// zone, within its end rule. Occurrences are wall-clock times, so 09:00 stays 09:00 across daylight-saving changes; the
/// instant a ticket opens is the occurrence less the lead days, in the schedule's time zone. Pure.
/// </summary>
public static class RecurringTicketCalendar
{
    /// <summary>
    /// Gets the time zone of a schedule, or UTC when it names none or one that doesn't exist.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <returns>The time zone.</returns>
    public static DateTimeZone ZoneOf(RecurringTicketSchedule schedule)
        => string.IsNullOrWhiteSpace(schedule?.TimeZoneId) ? DateTimeZone.Utc : DateTimeZoneProviders.Tzdb.GetZoneOrNull(schedule.TimeZoneId.Trim()) ?? DateTimeZone.Utc;

    /// <summary>
    /// Lists a schedule's occurrences in order, within its end rule.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <returns>The occurrences, as wall-clock times; none when its rule doesn't parse.</returns>
    public static IEnumerable<LocalDateTime> Occurrences(RecurringTicketSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        if (string.IsNullOrWhiteSpace(schedule.RecurrenceRule) || !RecurrenceRule.TryParse(schedule.RecurrenceRule.Trim(), out var rule, out _))
        {
            return [];
        }

        var start = LocalDate.FromDateOnly(schedule.StartsOn) + LocalTime.FromTimeOnly(schedule.TimeOfDay);

        return Bounded(schedule, RecurrenceExpander.GetOccurrences(rule, start, ZoneOf(schedule)));
    }

    /// <summary>
    /// Finds a schedule's first occurrence after a wall-clock time.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="after">The time, or <see langword="null"/> for the first occurrence.</param>
    /// <returns>The occurrence, or <see langword="null"/> when the schedule has none left.</returns>
    public static LocalDateTime? NextAfter(RecurringTicketSchedule schedule, LocalDateTime? after)
    {
        foreach (var occurrence in Occurrences(schedule))
        {
            if (after is null || occurrence > after.Value)
            {
                return occurrence;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the instant an occurrence's ticket opens: the occurrence less the lead days, in the schedule's time zone. A
    /// wall-clock time skipped by a daylight-saving change moves forward by the gap; a repeated one takes the earlier
    /// instant.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="occurrence">The occurrence.</param>
    /// <returns>The instant, in UTC.</returns>
    public static DateTime RunUtc(RecurringTicketSchedule schedule, LocalDateTime occurrence)
        => ZoneOf(schedule).AtLeniently(occurrence.PlusDays(-Math.Max(0, schedule.LeadDays))).ToDateTimeUtc();

    /// <summary>
    /// Turns a stored wall-clock time into a <see cref="LocalDateTime"/>.
    /// </summary>
    /// <param name="value">The stored time.</param>
    /// <returns>The time, or <see langword="null"/>.</returns>
    public static LocalDateTime? ToLocal(DateTime? value)
        => value is { } time ? LocalDateTime.FromDateTime(DateTime.SpecifyKind(time, DateTimeKind.Unspecified)) : null;

    /// <summary>
    /// Turns a wall-clock time into the value stored on a schedule.
    /// </summary>
    /// <param name="value">The time.</param>
    /// <returns>The stored value, or <see langword="null"/>.</returns>
    public static DateTime? ToStored(LocalDateTime? value)
        => value is { } time ? DateTime.SpecifyKind(time.ToDateTimeUnspecified(), DateTimeKind.Unspecified) : null;

    /// <summary>
    /// Sets a schedule's next occurrence, and the instant its ticket opens, from its rule after its last handled occurrence
    /// (or from its start), so a changed rule, start, time zone or lead days take effect.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    public static void Plan(RecurringTicketSchedule schedule)
        => PlanAfter(schedule, ToLocal(schedule?.LastOccurrence));

    /// <summary>
    /// Sets a schedule's next occurrence to its first occurrence after a wall-clock time, with the instant its ticket opens;
    /// both are cleared when the schedule has none left.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="after">The time, or <see langword="null"/> for the first occurrence.</param>
    public static void PlanAfter(RecurringTicketSchedule schedule, LocalDateTime? after)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var next = NextAfter(schedule, after);

        schedule.NextOccurrence = ToStored(next);
        schedule.NextRunUtc = next is { } occurrence ? RunUtc(schedule, occurrence) : null;
    }

    /// <summary>
    /// Passes over the occurrences whose ticket was due before a time without opening them, as when a schedule that was off
    /// is turned on again: they count as handled, so the next occurrence is the first still to come.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="utcNow">The time, in UTC.</param>
    public static void SkipPast(RecurringTicketSchedule schedule, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        Plan(schedule);

        for (var passed = 0; passed < 10_000 && schedule.NextRunUtc is { } runUtc && runUtc < utcNow; passed++)
        {
            schedule.LastOccurrence = schedule.NextOccurrence;
            Plan(schedule);
        }
    }

    private static IEnumerable<LocalDateTime> Bounded(RecurringTicketSchedule schedule, IEnumerable<LocalDateTime> occurrences)
    {
        var count = 0;
        var lastDay = schedule.EndRule == RecurringTicketEndRule.OnDate && schedule.EndsOn is { } endsOn ? LocalDate.FromDateOnly(endsOn) : (LocalDate?)null;
        var most = schedule.EndRule == RecurringTicketEndRule.AfterOccurrences ? schedule.EndAfterOccurrences : null;

        foreach (var occurrence in occurrences)
        {
            if ((lastDay is { } day && occurrence.Date > day) || (most is { } limit && count >= limit))
            {
                yield break;
            }

            count++;

            yield return occurrence;
        }
    }
}
