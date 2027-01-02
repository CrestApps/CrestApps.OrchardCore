using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// A record a run brought, which is now compared.
/// </summary>
/// <param name="Plan">Takes what the comparison finds.</param>
/// <param name="Target">The record here.</param>
/// <param name="Comparison">Puts the values next to each other.</param>
public sealed record MoodleRecordCheck(MoodleCarryPlan Plan, RecordRef Target, MoodleComparison Comparison)
{
    /// <summary>
    /// Gets the record in Moodle.
    /// </summary>
    public MoodleRecord Record => Plan.Record;

    /// <summary>
    /// Says that the record is not here any more.
    /// </summary>
    public void Miss()
        => Plan.Settle(ImportOutcome.Conflict, MoodleComparisonReasons.Missing);

    /// <summary>
    /// Says what the comparison found.
    /// </summary>
    public void Settle()
        => Comparison.Settle(Plan);
}
