using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The days of a new pay run that nobody gave.
/// </summary>
public static class PayRunDates
{
    /// <summary>
    /// Takes the days that are missing from the pay schedule: the period that has the day given, or today's, and its pay date.
    /// </summary>
    /// <param name="schedule">The pay schedule.</param>
    /// <param name="today">Today, in the site's time zone.</param>
    /// <param name="periodStart">The first day of the period, or <see langword="null"/>.</param>
    /// <param name="periodEnd">The last day of the period, or <see langword="null"/>.</param>
    /// <param name="payDate">The pay date, or <see langword="null"/>.</param>
    /// <returns>The period and the pay date.</returns>
    public static (DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly PayDate) Complete(PaySchedule schedule, DateOnly today, DateOnly? periodStart, DateOnly? periodEnd, DateOnly? payDate)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var (start, end) = schedule.PeriodOn(periodStart ?? periodEnd ?? today);
        var last = periodEnd ?? end;

        return (periodStart ?? start, last, payDate ?? schedule.PayDateFor(last));
    }
}
