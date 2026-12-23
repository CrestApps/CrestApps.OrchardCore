using System.Globalization;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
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
    /// <param name="isTakenOver">Tells whether its renewal bills a line's period, from its first to its last day, whole;
    /// <see langword="null"/> when no renewal runs after it.</param>
    /// <param name="today">The day.</param>
    /// <param name="claims">The days billed already, the first billed first: they stay with the form that billed them.</param>
    /// <returns>The periods, the earliest first.</returns>
    public static IReadOnlyList<AgreementLinePeriod> PeriodsOf(Agreement agreement, AgreementTermsTimeline timeline, Func<string, DateOnly, DateOnly, bool> isTakenOver, DateOnly today, IReadOnlyList<AgreementLineClaim> claims = null)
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
            var billed = (claims ?? []).Where(claim => string.Equals(claim.AdditionId, id, StringComparison.Ordinal)).ToList();
            var known = timeline.FormsOf(id).ToList();
            var forms = known.Concat(billed.Where(claim => claim.Terms is not null).Select(claim => claim.Terms)).ToList();
            var first = known.Select(form => form.Start ?? agreement.StartDate).Concat(billed.Where(claim => claim.Terms is not null).Select(claim => claim.First)).Min();

            foreach (var (frequency, timing) in forms.Select(form => (form.Frequency, form.Timing)).Distinct())
            {
                var (start, end) = AgreementAdditionCalculator.PeriodOf(frequency, first > agreement.StartDate ? first : agreement.StartDate);

                for (; start <= today && !(lastDay < start); (start, end) = AgreementAdditionCalculator.PeriodOf(frequency, end.AddDays(1)))
                {
                    var days = DaysOf(agreement, timeline, id, frequency, timing, start, end, lastDay, suspended, billed);

                    if (days.Count == 0)
                    {
                        continue;
                    }

                    var planKey = frequency + ":" + timing;
                    var period = new AgreementLinePeriod(KeyOf(id, frequency, timing, start), planKey, start, end, days)
                    {
                        AdditionId = id,
                        IsCut = billed.Exists(claim => claim.PlanKey != planKey && claim.First <= end && claim.Last >= start),
                        IsForgotten = !known.Exists(form => form.Frequency == frequency && form.Timing == timing),
                    };

                    // A period billed whole that goes on in the renewal is billed once: by the renewal when that bills all of
                    // it, or else by each for its own days. One that was billed here already stays here.
                    if (period.IsWhole && isTakenOver is not null && agreement.EndDate < end)
                    {
                        if (!billed.Exists(claim => claim.First <= end && claim.Last >= start) && isTakenOver(id, start, end))
                        {
                            continue;
                        }

                        period = period with { IsShared = true };
                    }

                    periods.Add(period);
                }
            }
        }

        return [.. periods.OrderBy(period => period.DueDate).ThenBy(period => period.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Lists the days of each recurring line that are billed, from what is written down. Days given back on an issued credit
    /// note don't count once nothing of their period is asked for any more.
    /// </summary>
    /// <param name="charges">What was billed.</param>
    /// <returns>The days, the first billed first.</returns>
    public static IEnumerable<AgreementLineClaim> ClaimsOf(IEnumerable<AgreementBillingCharge> charges)
    {
        ArgumentNullException.ThrowIfNull(charges);

        foreach (var period in charges.Where(charge => charge.Kind == AgreementBillingChargeKind.RecurringLine).GroupBy(charge => charge.Key, StringComparer.Ordinal))
        {
            var billed = period.Where(charge => charge.InvoiceId is not null && charge.ServiceStart is not null).ToList();
            var parts = period.Key.Split('|');

            // An id may hold the separator too, so the key is read from its end.
            if (billed.Count == 0
                || AskedOf(period) == 0
                || parts.Length < 4
                || !Enum.TryParse<AdditionFrequency>(parts[^3], out var frequency)
                || !Enum.TryParse<AdditionTiming>(parts[^2], out var timing)
                || !DateOnly.TryParseExact(parts[^1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            {
                continue;
            }

            var isWhole = billed.Exists(charge => charge.IsWhole);
            var id = string.Join('|', parts[..^3])["line:".Length..];

            yield return new AgreementLineClaim(
                id,
                frequency + ":" + timing,
                billed.Min(charge => charge.ServiceStart.Value),
                isWhole ? AgreementAdditionCalculator.PeriodOf(frequency, start).End : billed.Max(charge => charge.ServiceEnd ?? charge.ServiceStart.Value),
                new AgreementAddition
                {
                    Id = id,
                    Description = billed[^1].Description,
                    Quantity = billed[^1].Quantity,
                    Frequency = frequency,
                    Timing = timing,
                    ProRata = isWhole ? AdditionProRata.None : AdditionProRata.Daily,
                });
        }
    }

    /// <summary>
    /// Gives what the customer is asked for: what was invoiced, less what was credited on issued credit notes.
    /// </summary>
    /// <param name="charges">The charges of one key.</param>
    /// <returns>The amount.</returns>
    public static decimal AskedOf(IEnumerable<AgreementBillingCharge> charges)
        => charges.Where(charge => !charge.IsWaived && !charge.IsDrafted).Sum(charge => charge.Amount);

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

        if (period.IsWhole && !period.IsCut)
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
        List<(DateOnly First, DateOnly? Last)> suspended,
        List<AgreementLineClaim> billed)
    {
        // The days something changes: between two of them, every day is like the first.
        var cuts = new SortedSet<DateOnly> { start };

        foreach (var day in timeline.Changes
            .Append(agreement.StartDate)
            .Append(lastDay?.AddDays(1) ?? start)
            .Concat(timeline.FormsOf(additionId).SelectMany(form => new[] { form.Start ?? start, form.End?.AddDays(1) ?? start }))
            .Concat(suspended.SelectMany(days => new[] { days.First, days.Last?.AddDays(1) ?? start }))
            .Concat(billed.SelectMany(claim => new[] { claim.First, claim.Last.AddDays(1) })))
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
                || terms.Start > first
                || terms.End < first)
            {
                continue;
            }

            // A day that is billed stays with the frequency and timing that billed it, at the terms they last had.
            if (billed.Find(claim => claim.Covers(first)) is { } claim)
            {
                if (claim.PlanKey != frequency + ":" + timing)
                {
                    continue;
                }

                if (terms.Frequency != frequency || terms.Timing != timing)
                {
                    terms = timeline.LastFormOf(additionId, frequency, timing, first) ?? claim.Terms;
                }
            }
            else if (terms.Frequency != frequency || terms.Timing != timing)
            {
                continue;
            }

            stretches.Add(new AgreementLineDays(first, i + 1 < list.Count ? list[i + 1].AddDays(-1) : end, terms));
        }

        return stretches;
    }

    /// <summary>
    /// Tells whether an agreement runs on any of some days: it isn't suspended on all of them.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="first">The first day.</param>
    /// <param name="last">The last day; before the first when there are none.</param>
    /// <returns>Whether it does.</returns>
    public static bool RunsBetween(Agreement agreement, DateOnly first, DateOnly last)
    {
        var suspended = SuspendedDaysOf(agreement);

        for (var day = first; day <= last;)
        {
            var index = suspended.FindIndex(days => days.First <= day && !(days.Last < day));

            if (index < 0)
            {
                return true;
            }

            if (suspended[index].Last is not { } until)
            {
                return false;
            }

            day = until.AddDays(1);
        }

        return false;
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
