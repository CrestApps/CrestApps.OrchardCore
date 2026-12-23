using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// What one period of a recurring line bills: the quantity read on the run day, the share of the period it runs and the
/// amount.
/// </summary>
/// <param name="AdditionId">The line.</param>
/// <param name="PeriodStart">The period's first day.</param>
/// <param name="PeriodEnd">The period's last day.</param>
/// <param name="Quantity">The quantity, frozen on the run day.</param>
/// <param name="Share">The share of the period billed: 1, or the days the line runs over the period's days.</param>
/// <param name="Amount">The amount: quantity times unit price times share, rounded to the agreement currency's minor unit.</param>
/// <param name="Cost">The cost: quantity times unit cost times share, to the cent.</param>
public sealed record AdditionCharge(string AdditionId, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Quantity, decimal Share, decimal Amount, decimal Cost);

/// <summary>
/// Computes recurring lines (plan M09 C and D rule 6): a quantity is read from its source on the run day and frozen;
/// a period the line runs only part of is billed whole or by its share of days.
/// </summary>
public static class AgreementAdditionCalculator
{
    /// <summary>
    /// Gives the calendar period of a frequency that holds a day.
    /// </summary>
    /// <param name="frequency">The frequency.</param>
    /// <param name="date">The day.</param>
    /// <returns>The period's first and last day.</returns>
    public static (DateOnly Start, DateOnly End) PeriodOf(AdditionFrequency frequency, DateOnly date)
        => EntitlementCalculator.CalendarPeriodOf(
            frequency switch
            {
                AdditionFrequency.Quarter => EntitlementPeriod.Quarter,
                AdditionFrequency.Year => EntitlementPeriod.Year,
                _ => EntitlementPeriod.Month,
            },
            date);

    /// <summary>
    /// Reads a line's quantity on the run day: its fixed quantity, or its source's.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="addition">The line.</param>
    /// <param name="runDate">The run day.</param>
    /// <param name="sources">The quantity sources.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The quantity, or <see langword="null"/> when its source is unknown or can't tell; that line alone is
    /// then not billed.</returns>
    public static async Task<decimal?> ReadQuantityAsync(Agreement agreement, AgreementAddition addition, DateOnly runDate, IEnumerable<IAdditionQuantitySource> sources, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addition);

        if (string.IsNullOrEmpty(addition.QuantitySource))
        {
            return addition.Quantity;
        }

        var source = (sources ?? []).FirstOrDefault(candidate => string.Equals(candidate.Kind, addition.QuantitySource, StringComparison.Ordinal));

        return source is null ? null : await source.GetQuantityAsync(agreement, runDate, cancellationToken);
    }

    /// <summary>
    /// Computes one period of a line. A period the agreement covers only in part is billed by its share of days when the
    /// line is pro-rata (<see cref="AdditionProRata.Daily"/>), and whole otherwise, once: when the agreement was renewed
    /// and ends before the period does, the renewal, in force for the rest of the period, bills it whole, and the
    /// agreement bills nothing for it.
    /// </summary>
    /// <param name="agreement">The agreement, whose dates bound the line's.</param>
    /// <param name="addition">The line.</param>
    /// <param name="periodStart">The period's first day.</param>
    /// <param name="quantity">The quantity read on the run day.</param>
    /// <param name="renewed">Whether the agreement has a renewal, which starts the day after its end.</param>
    /// <returns>The charge, or <see langword="null"/> when the line doesn't run in the period or its renewal bills it.</returns>
    public static AdditionCharge Charge(Agreement agreement, AgreementAddition addition, DateOnly periodStart, decimal quantity, bool renewed = false)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(addition);

        var (start, end) = PeriodOf(addition.Frequency, periodStart);
        var first = Max(start, addition.Start ?? agreement.StartDate, agreement.StartDate);

        // A canceled agreement bills through the day it was canceled, though its agreed end is later.
        var last = Min(end, addition.End ?? end, AgreementPeriods.LastDayOf(agreement) ?? end);

        if (last < first || renewed && addition.ProRata != AdditionProRata.Daily && agreement.EndDate is { } agreementEnd && agreementEnd < end)
        {
            return null;
        }

        var share = addition.ProRata == AdditionProRata.Daily
            ? (decimal)(last.DayNumber - first.DayNumber + 1) / (end.DayNumber - start.DayNumber + 1)
            : 1m;

        return new AdditionCharge(
            addition.Id,
            start,
            end,
            quantity,
            share,
            CurrencyScale.Round(quantity * addition.UnitPrice * share, agreement.Currency),
            CurrencyScale.Round(quantity * addition.UnitCost * share, agreement.Currency));
    }

    /// <summary>
    /// Gives the day a period of a line is billed: its first day in advance, its last in arrears.
    /// </summary>
    /// <param name="addition">The line.</param>
    /// <param name="periodStart">A day of the period.</param>
    /// <returns>The billing day.</returns>
    public static DateOnly BillingDay(AgreementAddition addition, DateOnly periodStart)
    {
        ArgumentNullException.ThrowIfNull(addition);

        var (start, end) = PeriodOf(addition.Frequency, periodStart);

        return addition.Timing == AdditionTiming.Arrears ? end : start;
    }

    private static DateOnly Max(params DateOnly[] dates)
        => dates.Max();

    private static DateOnly Min(params DateOnly[] dates)
        => dates.Min();
}
