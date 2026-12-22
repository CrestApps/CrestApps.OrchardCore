using System.Globalization;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Works out what each period of an agreement's recurring lines comes to, from the terms in effect on each of its days.
/// Pure: the same agreement always gives the same periods, keys and amounts.
/// </summary>
internal static class AgreementBillingCalculator
{
    /// <summary>
    /// Gives the frequency and timing of a recurring line, whose lines share a recurring plan.
    /// </summary>
    /// <param name="addition">The line.</param>
    /// <returns>The key, such as <c>Month:Advance</c>.</returns>
    public static string PlanKeyOf(AgreementAddition addition)
        => addition.Frequency + ":" + addition.Timing;

    /// <summary>
    /// Gives the schedule of the plan of a frequency and timing: the first day of each calendar month, quarter or year in
    /// advance, the last in arrears. A plan starts on one of those days, which its quarters are counted from.
    /// </summary>
    /// <param name="frequency">The frequency.</param>
    /// <param name="timing">The timing.</param>
    /// <returns>The recurrence rule.</returns>
    public static string RuleOf(AdditionFrequency frequency, AdditionTiming timing)
    {
        var arrears = timing == AdditionTiming.Arrears;
        var day = arrears ? "-1" : "1";

        return frequency switch
        {
            AdditionFrequency.Quarter => "FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=" + day,
            AdditionFrequency.Year => "FREQ=YEARLY;BYMONTH=" + (arrears ? "12" : "1") + ";BYMONTHDAY=" + day,
            _ => "FREQ=MONTHLY;BYMONTHDAY=" + day,
        };
    }

    /// <summary>
    /// Gives the first day on or after a day that a plan of a frequency and timing runs.
    /// </summary>
    /// <param name="frequency">The frequency.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="day">The day.</param>
    /// <returns>The run day.</returns>
    public static DateOnly RunDayOnOrAfter(AdditionFrequency frequency, AdditionTiming timing, DateOnly day)
    {
        var (start, end) = AgreementAdditionCalculator.PeriodOf(frequency, day);

        return timing == AdditionTiming.Arrears ? end : start == day ? start : end.AddDays(1);
    }

    /// <summary>
    /// Lists the periods of an agreement's recurring lines that started by a day.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="timeline">Its recurring lines on each day.</param>
    /// <param name="renewed">Whether another agreement carries it on after its end.</param>
    /// <param name="today">The day.</param>
    /// <returns>The periods, the earliest first.</returns>
    public static IReadOnlyList<AgreementLinePeriod> PeriodsOf(Agreement agreement, AgreementTermsTimeline timeline, bool renewed, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(timeline);

        var periods = new List<AgreementLinePeriod>();
        var lastDay = AgreementPeriods.LastDayOf(agreement);

        if (lastDay < agreement.StartDate)
        {
            return periods;
        }

        var suspended = SuspendedDaysOf(agreement);

        foreach (var id in timeline.AdditionIds)
        {
            var forms = timeline.FormsOf(id).ToList();

            foreach (var (frequency, timing) in forms.Select(form => (form.Frequency, form.Timing)).Distinct())
            {
                var first = forms.Select(form => form.Start ?? agreement.StartDate).Min();
                var (start, end) = AgreementAdditionCalculator.PeriodOf(frequency, first > agreement.StartDate ? first : agreement.StartDate);

                for (; start <= today && !(lastDay < start); (start, end) = AgreementAdditionCalculator.PeriodOf(frequency, end.AddDays(1)))
                {
                    var days = DaysOf(agreement, timeline, id, frequency, timing, start, end, lastDay, suspended);

                    if (days.Count == 0)
                    {
                        continue;
                    }

                    var period = new AgreementLinePeriod(KeyOf(id, frequency, timing, start), frequency + ":" + timing, start, end, days);

                    // A period billed whole belongs to the agreement that runs at its end.
                    if (period.IsWhole && renewed && agreement.EndDate < end)
                    {
                        continue;
                    }

                    periods.Add(period);
                }
            }
        }

        return [.. periods.OrderBy(period => period.DueDate).ThenBy(period => period.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Works out what a period comes to: whole, or by its share of days. The amount of each stretch of days is the
    /// difference of two rounded running totals, so however a period is cut, its parts add up to the whole to the cent.
    /// Amounts are rounded to the currency's minor unit, halves away from zero.
    /// </summary>
    /// <param name="period">The period.</param>
    /// <param name="quantity">The quantity read from the line's source, or <see langword="null"/> for the quantity its
    /// terms name.</param>
    /// <param name="currency">The currency.</param>
    /// <returns>The amount.</returns>
    public static decimal AmountOf(AgreementLinePeriod period, decimal? quantity, string currency)
    {
        ArgumentNullException.ThrowIfNull(period);

        if (period.IsWhole)
        {
            return CurrencyScale.Round((quantity ?? period.Terms.Quantity) * period.Terms.UnitPrice, currency);
        }

        var amount = 0m;

        foreach (var days in period.Days)
        {
            var whole = (quantity ?? days.Terms.Quantity) * days.Terms.UnitPrice;

            amount += RunningTotal(whole, days.Last.DayNumber - period.Start.DayNumber + 1) - RunningTotal(whole, days.First.DayNumber - period.Start.DayNumber);
        }

        return amount;

        decimal RunningTotal(decimal whole, int count)
            => CurrencyScale.Round(whole * count / period.Length, currency);
    }

    /// <summary>
    /// Gives the key of a period of a recurring line. A renewal keeps the ids of the lines, so it gives the same key for
    /// the period both agreements run in.
    /// </summary>
    private static string KeyOf(string additionId, AdditionFrequency frequency, AdditionTiming timing, DateOnly start)
        => string.Create(CultureInfo.InvariantCulture, $"line:{additionId}|{frequency}|{timing}|{start:yyyy-MM-dd}");

    private static List<AgreementLineDays> DaysOf(
        Agreement agreement,
        AgreementTermsTimeline timeline,
        string additionId,
        AdditionFrequency frequency,
        AdditionTiming timing,
        DateOnly start,
        DateOnly end,
        DateOnly? lastDay,
        List<(DateOnly First, DateOnly? Last)> suspended)
    {
        // The days something changes: between two of them, every day is like the first.
        var cuts = new SortedSet<DateOnly> { start };

        foreach (var day in timeline.Changes
            .Append(agreement.StartDate)
            .Append(lastDay?.AddDays(1) ?? start)
            .Concat(timeline.FormsOf(additionId).SelectMany(form => new[] { form.Start ?? start, form.End?.AddDays(1) ?? start }))
            .Concat(suspended.SelectMany(days => new[] { days.First, days.Last?.AddDays(1) ?? start })))
        {
            if (day > start && day <= end)
            {
                cuts.Add(day);
            }
        }

        var stretches = new List<AgreementLineDays>();
        var list = cuts.ToList();

        for (var i = 0; i < list.Count; i++)
        {
            var first = list[i];

            if (first < agreement.StartDate
                || lastDay < first
                || suspended.Exists(days => days.First <= first && !(days.Last < first))
                || timeline.On(additionId, first) is not { } terms
                || terms.Frequency != frequency
                || terms.Timing != timing
                || terms.Start > first
                || terms.End < first)
            {
                continue;
            }

            stretches.Add(new AgreementLineDays(first, i + 1 < list.Count ? list[i + 1].AddDays(-1) : end, terms));
        }

        return stretches;
    }

    // From the day the agreement was suspended to the day before it was resumed. One canceled while suspended never ran
    // again.
    private static List<(DateOnly First, DateOnly? Last)> SuspendedDaysOf(Agreement agreement)
    {
        var days = new List<(DateOnly First, DateOnly? Last)>();

        foreach (var suspension in agreement.Suspensions ?? [])
        {
            var first = AgreementPeriods.DayOf(agreement, suspension.FromUtc);
            DateOnly? last = suspension.ToUtc is not { } to || agreement.Status == AgreementStatus.Canceled && to >= agreement.CanceledUtc
                ? null
                : AgreementPeriods.DayOf(agreement, to).AddDays(-1);

            if (last is null || last >= first)
            {
                days.Add((first, last));
            }
        }

        return days;
    }
}
