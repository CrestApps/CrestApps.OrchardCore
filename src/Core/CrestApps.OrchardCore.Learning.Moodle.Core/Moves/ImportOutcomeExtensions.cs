using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Reads outcomes of the ledger.
/// </summary>
internal static class ImportOutcomeExtensions
{
    /// <summary>
    /// Gets whether the record of Moodle has one here, or will have one when the run is not a dry run.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool IsCarried(this ImportOutcome outcome)
        => outcome is ImportOutcome.Created or ImportOutcome.Matched or ImportOutcome.Updated or ImportOutcome.Unchanged or ImportOutcome.Conflict;
}
