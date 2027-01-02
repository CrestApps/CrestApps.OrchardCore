using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// The rules of posting an approved period (plan M13 rule 4, M09 rules 4, 5 and 9), with no store: entries are counted
/// in start order (then entry id); only billable-stage entries that are not work order time are rated and consume a
/// balance; an entry charged to a record is rounded up by the record's rounding before it counts; the minutes the
/// record doesn't cover are billed, one item per entry, at the entry's rate, rounded to the minor unit of the rate's
/// currency half away from zero.
/// </summary>
public static class TimeEntryPostingCalculator
{
    /// <summary>
    /// The error of an entry of zero or fewer minutes.
    /// </summary>
    public const string InvalidMinutes = "invalid-minutes";

    /// <summary>
    /// The error of a rounding other than 0, 6, 15 or 30 minutes.
    /// </summary>
    public const string InvalidRounding = "invalid-rounding";

    /// <summary>
    /// The roundings a record may have, in minutes.
    /// </summary>
    public static readonly IReadOnlyList<int> Roundings = [0, 6, 15, 30];

    /// <summary>
    /// Posts a period.
    /// </summary>
    /// <param name="entries">The period's entries, in any order.</param>
    /// <param name="coverage">The cover of each record entries are charged to, by <c>Kind:Id</c>; a record it doesn't name
    /// covers nothing and doesn't round.</param>
    /// <returns>The items and snapshots, or the error.</returns>
    public static TimePostingCalculation Calculate(IEnumerable<TimePostingEntry> entries, IReadOnlyDictionary<string, TimeChargeCoverage> coverage)
    {
        ArgumentNullException.ThrowIfNull(entries);

        coverage ??= new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

        var ordered = Order(entries).ToList();

        if (ordered.Any(entry => entry.Minutes <= 0))
        {
            return new TimePostingCalculation { Error = InvalidMinutes };
        }

        if (coverage.Values.Any(cover => cover is not null && !Roundings.Contains(cover.RoundingMinutes)))
        {
            return new TimePostingCalculation { Error = InvalidRounding };
        }

        var result = new TimePostingCalculation();

        foreach (var entry in ordered)
        {
            // Work order labor is billed by Work Orders; time of a stage that isn't billed is neither rated nor billed.
            if (entry.IsWorkOrder || !entry.StageBillable)
            {
                continue;
            }

            result.Snapshots.Add((entry.Id, entry.BillRate));

            var cover = entry.ChargedTo is not null && coverage.TryGetValue(entry.ChargedTo, out var found) ? found : null;
            var rounded = cover is null ? entry.Minutes : RoundUp(entry.Minutes, cover.RoundingMinutes);
            var covered = cover?.Kind switch
            {
                TimeCoverageKind.Unlimited => rounded,
                TimeCoverageKind.Hours => Math.Clamp(cover.CoveredMinutes.GetValueOrDefault(entry.Id), 0, rounded),
                _ => 0,
            };
            var billed = rounded - covered;

            if (billed > 0)
            {
                result.Items.Add((entry.Id, billed, Amount(billed, entry.BillRate, entry.Currency)));
            }
        }

        return result;
    }

    /// <summary>
    /// Splits a balance among entries charged to one record, in start order (then entry id): each is rounded up, takes
    /// what is left of the balance and goes into overage for the rest. A negative balance counts as nothing left.
    /// </summary>
    /// <param name="entries">The billable entries charged to the record, in any order.</param>
    /// <param name="balanceMinutesLeft">The minutes left for them before any of them is counted.</param>
    /// <param name="roundingMinutes">The record's rounding.</param>
    /// <returns>The covered minutes of each entry, by entry id.</returns>
    public static IReadOnlyDictionary<string, int> SplitBalance(IEnumerable<TimePostingEntry> entries, int balanceMinutesLeft, int roundingMinutes)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var left = Math.Max(0, balanceMinutesLeft);
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in Order(entries).Where(entry => entry.StageBillable && !entry.IsWorkOrder))
        {
            var rounded = RoundUp(entry.Minutes, roundingMinutes);
            var take = Math.Min(left, rounded);

            covered[entry.Id] = take;
            left -= take;
        }

        return covered;
    }

    /// <summary>
    /// Rounds minutes up to a multiple of the rounding; 0 leaves them.
    /// </summary>
    /// <param name="minutes">The minutes.</param>
    /// <param name="roundingMinutes">The rounding.</param>
    /// <returns>The rounded minutes.</returns>
    public static int RoundUp(int minutes, int roundingMinutes)
        => roundingMinutes <= 0 || minutes % roundingMinutes == 0 ? minutes : ((minutes / roundingMinutes) + 1) * roundingMinutes;

    /// <summary>
    /// The amount of minutes at an hourly rate, rounded to the minor unit of the rate's currency half away from zero.
    /// </summary>
    /// <param name="minutes">The minutes.</param>
    /// <param name="hourlyRate">The rate of an hour.</param>
    /// <param name="currency">The rate's currency; two decimals when <see langword="null"/>.</param>
    /// <returns>The amount.</returns>
    public static decimal Amount(int minutes, decimal hourlyRate, string currency = null)
        => CurrencyScale.Round(minutes * hourlyRate / 60m, currency);

    private static IEnumerable<TimePostingEntry> Order(IEnumerable<TimePostingEntry> entries)
        => entries.OrderBy(entry => entry.StartUtc).ThenBy(entry => entry.Id, StringComparer.Ordinal);
}
