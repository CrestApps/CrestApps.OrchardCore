namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Reads the work of the runs.
/// </summary>
public interface IMoodleRunStore
{
    /// <summary>
    /// Finds the work of a run.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The work, or <see langword="null"/>.</returns>
    Task<MoodleRun> FindAsync(string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the work of several runs.
    /// </summary>
    /// <param name="runIds">The runs.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The work, by run.</returns>
    Task<IReadOnlyDictionary<string, MoodleRun>> FindAsync(IReadOnlyCollection<string> runIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves how far the work is, in the current session. The save fails when another server changed it since.
    /// </summary>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(MoodleRun work, CancellationToken cancellationToken = default);
}
