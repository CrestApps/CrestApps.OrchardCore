using NodaTime;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Days in a person's time zone: where they start in UTC, which day an instant falls on, and how many minutes of a span
/// fall on each day.
/// </summary>
internal static class TimeApprovalDays
{
    /// <summary>
    /// Finds a time zone, or UTC when it isn't known.
    /// </summary>
    public static DateTimeZone Zone(string timeZoneId)
        => DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId ?? string.Empty) ?? DateTimeZone.Utc;

    /// <summary>
    /// Gets when a day starts, in UTC.
    /// </summary>
    public static DateTime StartUtc(DateOnly date, string timeZoneId)
        => Zone(timeZoneId).AtStartOfDay(new LocalDate(date.Year, date.Month, date.Day)).ToDateTimeUtc();

    /// <summary>
    /// Gets the day an instant falls on.
    /// </summary>
    public static DateOnly DayOf(DateTime utc, string timeZoneId)
    {
        var local = Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(Zone(timeZoneId)).Date;

        return new DateOnly(local.Year, local.Month, local.Day);
    }

    /// <summary>
    /// Gets the local date and time of an instant.
    /// </summary>
    public static DateTime Local(DateTime utc, string timeZoneId)
        => Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(Zone(timeZoneId)).ToDateTimeUnspecified();

    /// <summary>
    /// Gets the day a period's approval is due: the day after the period's last day (the time approval compliance KPI,
    /// plan section 19). Submitted on or before that day, in the person's time zone, is on time.
    /// </summary>
    public static DateOnly DueDate(DateOnly periodEnd)
        => periodEnd.AddDays(1);

    /// <summary>
    /// Gets whether an approval was first submitted late: on a day, in the person's time zone, after its due date.
    /// </summary>
    public static bool IsSubmittedLate(DateTime? submittedUtc, DateOnly periodEnd, string timeZoneId)
        => submittedUtc is { } submitted && DayOf(submitted, timeZoneId) > DueDate(periodEnd);

    /// <summary>
    /// Gets the Monday on or before a day: the start of its week.
    /// </summary>
    public static DateOnly MondayOf(DateOnly date)
        => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>
    /// Splits a span at the person's local midnights: the minutes that fall on each day.
    /// </summary>
    public static IEnumerable<(DateOnly Day, double Minutes)> MinutesByDay(DateTime startUtc, DateTime endUtc, string timeZoneId)
    {
        var zone = Zone(timeZoneId);
        var cursor = startUtc;

        while (cursor < endUtc)
        {
            var day = DayOf(cursor, timeZoneId);
            var next = zone.AtStartOfDay(new LocalDate(day.Year, day.Month, day.Day).PlusDays(1)).ToDateTimeUtc();
            var pieceEnd = next < endUtc ? next : endUtc;

            yield return (day, (pieceEnd - cursor).TotalMinutes);

            cursor = pieceEnd;
        }
    }
}
