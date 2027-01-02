using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The time rules of follow-ups, in a time zone: when each step is due, and the next time a send window is open.
/// </summary>
public static class FollowUpSchedules
{
    /// <summary>
    /// Builds the steps of a follow-up: one per offset, due that long after the anchor. Whole days are counted on the
    /// calendar of the time zone, so a step keeps the anchor's time of day across a daylight saving change; other
    /// offsets are elapsed time.
    /// </summary>
    /// <param name="anchorUtc">The anchor, in UTC.</param>
    /// <param name="offsets">The offsets.</param>
    /// <param name="timeZoneId">The time zone, an IANA id.</param>
    /// <returns>The steps, numbered from 1 in the order they are due.</returns>
    public static IReadOnlyList<FollowUpStep> BuildSteps(DateTime anchorUtc, IEnumerable<TimeSpan> offsets, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        var anchor = DateTime.SpecifyKind(anchorUtc, DateTimeKind.Utc);
        var steps = new List<FollowUpStep>();

        foreach (var offset in offsets.Where(offset => offset >= TimeSpan.Zero).Distinct().Order())
        {
            steps.Add(new FollowUpStep
            {
                Number = steps.Count + 1,
                Offset = offset,
                DueUtc = DueUtc(anchor, offset, timeZoneId),
                Status = FollowUpStepStatus.Scheduled,
            });
        }

        return steps;
    }

    /// <summary>
    /// Builds the steps of a follow-up that counts back from a date, such as the end of a trial: one per offset, due that
    /// long before the anchor. A step that was already due at <paramref name="nowUtc"/> is left out, because what it would
    /// say, such as "in 7 days", is no longer true.
    /// </summary>
    /// <param name="anchorUtc">The anchor, in UTC.</param>
    /// <param name="offsets">The offsets, as positive times.</param>
    /// <param name="timeZoneId">The time zone, an IANA id.</param>
    /// <param name="nowUtc">The current time, in UTC.</param>
    /// <returns>The steps, numbered from 1 in the order they are due, each with a negative offset.</returns>
    public static IReadOnlyList<FollowUpStep> BuildStepsBefore(DateTime anchorUtc, IEnumerable<TimeSpan> offsets, string timeZoneId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        var anchor = DateTime.SpecifyKind(anchorUtc, DateTimeKind.Utc);
        var steps = new List<FollowUpStep>();

        foreach (var offset in offsets.Where(offset => offset >= TimeSpan.Zero).Distinct().OrderDescending())
        {
            var dueUtc = DueUtc(anchor, -offset, timeZoneId);

            if (dueUtc <= nowUtc)
            {
                continue;
            }

            steps.Add(new FollowUpStep
            {
                Number = steps.Count + 1,
                Offset = -offset,
                DueUtc = dueUtc,
                Status = FollowUpStepStatus.Scheduled,
            });
        }

        return steps;
    }

    /// <summary>
    /// Gets when a step is due: the anchor plus the offset, with whole days counted on the time zone's calendar.
    /// </summary>
    /// <param name="anchorUtc">The anchor, in UTC.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="timeZoneId">The time zone, an IANA id.</param>
    /// <returns>The due time, in UTC.</returns>
    public static DateTime DueUtc(DateTime anchorUtc, TimeSpan offset, string timeZoneId)
    {
        var anchor = DateTime.SpecifyKind(anchorUtc, DateTimeKind.Utc);
        var days = offset.Days;
        var rest = offset - TimeSpan.FromDays(days);

        if (days == 0 || string.IsNullOrEmpty(timeZoneId))
        {
            return DateTime.SpecifyKind(anchor + offset, DateTimeKind.Utc);
        }

        var local = CalendarTime.ToLocal(anchor, timeZoneId).AddDays(days);

        return DateTime.SpecifyKind(CalendarTime.ToUtc(local, timeZoneId) + rest, DateTimeKind.Utc);
    }

    /// <summary>
    /// Gets the first time at or after <paramref name="utc"/> that the time-of-day part of a send window is open in a
    /// time zone. A window from 9:00 to 17:00 sends a step due at 18:00 at 9:00 the next day.
    /// </summary>
    /// <param name="utc">The earliest time, in UTC.</param>
    /// <param name="window">The window; <see langword="null"/> is always open.</param>
    /// <param name="timeZoneId">The time zone, an IANA id.</param>
    /// <returns>The time, in UTC.</returns>
    public static DateTime NextOpenUtc(DateTime utc, FollowUpSendWindow window, string timeZoneId)
    {
        var instant = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var from = window?.From ?? TimeSpan.Zero;
        var to = window?.To ?? TimeSpan.Zero;

        if (from == to)
        {
            return instant;
        }

        var zone = string.IsNullOrEmpty(timeZoneId) ? "UTC" : timeZoneId;
        var local = CalendarTime.ToLocal(instant, zone);
        var time = local.TimeOfDay;
        var wraps = to != TimeSpan.Zero && to < from;
        var end = to == TimeSpan.Zero ? TimeSpan.FromDays(1) : to;
        var open = wraps
            ? time >= from || time < to
            : time >= from && time < end;

        if (open)
        {
            return instant;
        }

        // Closed: the window next opens at its start today when that is still ahead, or tomorrow.
        var start = time < from ? local.Date + from : local.Date.AddDays(1) + from;
        var opens = CalendarTime.ToUtc(start, zone);

        // Ahead on the clock but behind in time: the start is in the hour that repeats when the clock goes back, and this
        // is its second pass, so the window opens the second time the clock shows it.
        if (opens < instant)
        {
            opens = CalendarTime.GetZone(zone).MapLocal(CalendarTime.ToLocalDateTime(start)).Last().ToDateTimeUtc();
        }

        return DateTime.SpecifyKind(opens, DateTimeKind.Utc);
    }
}
