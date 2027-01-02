namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Carries one kind of record from Moodle. A run gives it the records a batch at a time. Everything it writes goes through
/// the current session, which the run saves together with the ledger, so a batch is either carried and written down or not
/// carried at all.
/// </summary>
public interface IMoodleRecordCarrier : IMoodleRecordStage
{
    /// <summary>
    /// Does what was planned. A dry run never calls it.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plans">The plans. The carrier sets the record here and its version on those it writes.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default);
}
