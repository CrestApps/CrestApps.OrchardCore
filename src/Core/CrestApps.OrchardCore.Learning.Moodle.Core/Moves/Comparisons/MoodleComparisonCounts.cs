using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// How many records of a kind Moodle has, and how they compare with what is here.
/// </summary>
public sealed class MoodleComparisonCounts
{
    /// <summary>
    /// Gets or sets the kind, one of <see cref="MoodleTables"/>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets how many are the same here.
    /// </summary>
    public long Same { get; set; }

    /// <summary>
    /// Gets or sets how many have another value here.
    /// </summary>
    public long Different { get; set; }

    /// <summary>
    /// Gets or sets how many should be here and are not.
    /// </summary>
    public long Missing { get; set; }

    /// <summary>
    /// Gets or sets how many differences somebody accepted.
    /// </summary>
    public long Accepted { get; set; }

    /// <summary>
    /// Gets or sets how many stay in Moodle, for a reason the report of the run has.
    /// </summary>
    public long LeftOut { get; set; }

    /// <summary>
    /// Gets or sets how many could not be compared because of an error.
    /// </summary>
    public long Failed { get; set; }

    /// <summary>
    /// Gets how many Moodle has.
    /// </summary>
    public long InMoodle => Same + Different + Missing + Accepted + LeftOut + Failed;

    /// <summary>
    /// Gets how many somebody has to look at.
    /// </summary>
    public long Open => Different + Missing + Failed;

    /// <summary>
    /// Counts the outcomes of a comparison.
    /// </summary>
    /// <param name="totals">The totals of the run.</param>
    /// <param name="order">The kinds in the order of the stages. Others follow.</param>
    /// <returns>The counts of each kind.</returns>
    public static IReadOnlyList<MoodleComparisonCounts> Of(IEnumerable<ImportLedgerTotal> totals, IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(order);

        var kinds = order.Index().ToDictionary(pair => pair.Item, pair => pair.Index, StringComparer.Ordinal);

        return
        [
            .. totals
                .GroupBy(total => total.SourceKind, StringComparer.Ordinal)
                .OrderBy(group => kinds.GetValueOrDefault(group.Key, int.MaxValue))
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new MoodleComparisonCounts
                {
                    Kind = group.Key,
                    Same = Sum(group, total => total.Outcome == ImportOutcome.Unchanged),
                    Different = Sum(group, total => total is { Outcome: ImportOutcome.Conflict, ReasonCode: MoodleComparisonReasons.Different }),
                    Missing = Sum(group, total => total is { Outcome: ImportOutcome.Conflict, ReasonCode: MoodleComparisonReasons.Missing or MoodleComparisonReasons.NotMoved }),
                    Accepted = Sum(group, total => total is { Outcome: ImportOutcome.Conflict, ReasonCode: MoodleComparisonReasons.Accepted }),
                    LeftOut = Sum(group, total => total.Outcome == ImportOutcome.NotCarried),
                    Failed = Sum(group, total => total.Outcome == ImportOutcome.Failed),
                }),
        ];
    }

    private static long Sum(IEnumerable<ImportLedgerTotal> totals, Func<ImportLedgerTotal, bool> which)
        => totals.Where(which).Sum(total => total.Count);
}
