using CrestApps.OrchardCore.Agreements.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The days, periods and rounding of agreements. Pure.
/// </summary>
public static class AgreementPeriods
{
    /// <summary>
    /// Gives a time zone by id, or UTC when it isn't known.
    /// </summary>
    /// <param name="timeZoneId">The time zone.</param>
    /// <returns>The time zone.</returns>
    public static DateTimeZone ZoneOf(string timeZoneId)
        => string.IsNullOrEmpty(timeZoneId) ? DateTimeZone.Utc : DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId) ?? DateTimeZone.Utc;

    /// <summary>
    /// Gives the day it is at a moment in an agreement's time zone.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="utc">The moment, in UTC.</param>
    /// <returns>The day.</returns>
    public static DateOnly DayOf(Agreement agreement, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var date = Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(ZoneOf(agreement.TimeZoneId)).Date;

        return new DateOnly(date.Year, date.Month, date.Day);
    }

    /// <summary>
    /// Gives the period of an agreement's hours that holds a day: its whole period for a block, the calendar month
    /// (within its period) for an allowance. A day after the agreement ended gives its last period.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">The day.</param>
    /// <returns>The first and last day, the last <see langword="null"/> for a block with no end.</returns>
    public static (DateOnly Start, DateOnly? End) PeriodOf(Agreement agreement, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Hours?.Kind != AgreementHoursKind.MonthlyAllowance)
        {
            return (agreement.StartDate, LastDayOf(agreement));
        }

        var end = LastDayOf(agreement);

        if (end < date)
        {
            date = end.Value;
        }

        var first = new DateOnly(date.Year, date.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        return (first < agreement.StartDate ? agreement.StartDate : first, end < last ? end : last);
    }

    /// <summary>
    /// Gives the last day an agreement runs: its agreed end, or the day it was canceled when that is earlier.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The day, or <see langword="null"/> when it runs on.</returns>
    public static DateOnly? LastDayOf(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Status != AgreementStatus.Canceled || agreement.CanceledUtc is not { } canceledUtc)
        {
            return agreement.EndDate;
        }

        var canceled = DayOf(agreement, canceledUtc);

        return agreement.EndDate is { } end && end < canceled ? end : canceled;
    }

    /// <summary>
    /// Gives how many whole months a range of days is, such as 12 for 1 January to 31 December.
    /// </summary>
    /// <param name="start">The first day.</param>
    /// <param name="end">The last day.</param>
    /// <returns>The months, or <see langword="null"/> when the range isn't whole months.</returns>
    public static int? WholeMonths(DateOnly start, DateOnly end)
    {
        var next = end.AddDays(1);
        var months = ((next.Year - start.Year) * 12) + next.Month - start.Month;

        return months > 0 && start.AddMonths(months) == next ? months : null;
    }

    /// <summary>
    /// Gives the moment a day starts in an agreement's time zone, in UTC.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">The day.</param>
    /// <returns>The moment.</returns>
    public static DateTime StartOfDayUtc(Agreement agreement, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        return ZoneOf(agreement.TimeZoneId).AtStartOfDay(LocalDate.FromDateOnly(date)).ToDateTimeUtc();
    }

    /// <summary>
    /// Gives the moment a closed period started, in UTC.
    /// </summary>
    /// <param name="period">The closed period.</param>
    /// <param name="zone">The agreement's time zone, for a period that doesn't say.</param>
    /// <returns>The moment.</returns>
    internal static DateTime StartOf(AgreementClosedPeriod period, DateTimeZone zone)
        => period.StartUtc ?? zone.AtStartOfDay(LocalDate.FromDateOnly(period.Start)).ToDateTimeUtc();

    /// <summary>
    /// Gives the moment a closed period was over, in UTC.
    /// </summary>
    /// <param name="period">The closed period.</param>
    /// <param name="zone">The agreement's time zone, for a period that doesn't say.</param>
    /// <returns>The moment, which is the next period's.</returns>
    internal static DateTime EndOf(AgreementClosedPeriod period, DateTimeZone zone)
        => period.EndUtc ?? zone.AtStartOfDay(LocalDate.FromDateOnly(period.End.AddDays(1))).ToDateTimeUtc();

    /// <summary>
    /// Tells whether a moment is one of a closed period's.
    /// </summary>
    /// <param name="period">The closed period.</param>
    /// <param name="zone">The agreement's time zone, for a period that doesn't say.</param>
    /// <param name="utc">The moment, in UTC.</param>
    /// <returns>Whether it is.</returns>
    internal static bool Holds(AgreementClosedPeriod period, DateTimeZone zone, DateTime utc)
        => utc >= StartOf(period, zone) && utc < EndOf(period, zone);

    /// <summary>
    /// Gives the day usage counts on: its local day, but never a day of a closed period it isn't in, nor one outside the
    /// closed period it is in, as the local day can be once the agreement's time zone changed.
    /// </summary>
    /// <param name="closed">The closed periods.</param>
    /// <param name="zone">The agreement's time zone.</param>
    /// <param name="utc">When the usage started, in UTC.</param>
    /// <returns>The day.</returns>
    internal static DateOnly CountingDayOf(IEnumerable<AgreementClosedPeriod> closed, DateTimeZone zone, DateTime utc)
    {
        var date = Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(zone).Date;
        var day = new DateOnly(date.Year, date.Month, date.Day);

        foreach (var period in closed.OrderBy(period => period.End))
        {
            if (utc >= EndOf(period, zone))
            {
                day = day <= period.End ? period.End.AddDays(1) : day;
            }
            else if (utc >= StartOf(period, zone))
            {
                day = day > period.End ? period.End : day < period.Start ? period.Start : day;
            }
        }

        return day;
    }

    /// <summary>
    /// Rounds an entry of time up to the agreement's rounding.
    /// </summary>
    /// <param name="minutes">The minutes.</param>
    /// <param name="roundingMinutes">What to round up to; 0 keeps the minutes as they are.</param>
    /// <returns>The minutes counted.</returns>
    public static double Round(double minutes, int roundingMinutes)
        => minutes <= 0
            ? 0
            : roundingMinutes <= 0 ? minutes : Math.Ceiling(Math.Round(minutes, 6) / roundingMinutes) * roundingMinutes;
}
