using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Starts runs and changes where they stand. The work itself is done in the background.
/// </summary>
public interface IMoodleRunService
{
    /// <summary>
    /// Starts a run. One run is open at a time.
    /// </summary>
    /// <param name="sourceId">The source to read.</param>
    /// <param name="isDryRun">Whether it only finds out what would happen.</param>
    /// <param name="userId">The id of the user who starts it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or why it was refused.</returns>
    Task<MoodleRunResult> StartAsync(string sourceId, bool isDryRun, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a comparison of the site with Moodle. It writes nothing but what it found, and it is a run like the others:
    /// it can be paused and goes on after a restart.
    /// </summary>
    /// <param name="sourceId">The source to read.</param>
    /// <param name="userId">The id of the user who starts it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or why it was refused.</returns>
    Task<MoodleRunResult> StartComparisonAsync(string sourceId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the run or comparison that has not ended.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or <see langword="null"/>.</returns>
    Task<ImportRun> FindOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the last run that brought the records of a Moodle site and was finished.
    /// </summary>
    /// <param name="sourceSystem">The site, as in <see cref="MoodleSource.GetSourceSystem"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or <see langword="null"/>.</returns>
    Task<ImportRun> FindLastMoveAsync(string sourceSystem, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses a run after the batch it works on.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it is paused.</returns>
    Task<MoodleRunResult> PauseAsync(string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes on with a run that was paused or stopped itself. The records that failed until now are accepted.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it goes on.</returns>
    Task<MoodleRunResult> ResumeAsync(string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a run before it is finished. What it carried stays.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it was ended.</returns>
    Task<MoodleRunResult> CancelAsync(string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Does one stage of a run again from its first record, such as after what made its records fail was put right.
    /// </summary>
    /// <param name="runId">The run, which must have ended, or be paused or stopped.</param>
    /// <param name="kind">The kind of record of the stage.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it is done again.</returns>
    Task<MoodleRunResult> RepeatStageAsync(string runId, string kind, CancellationToken cancellationToken = default);
}
