namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Does the runs of a campaign, one after the other, on a site of its own.
/// </summary>
public interface IOfficeWorker : IAsyncDisposable
{
    /// <summary>
    /// Runs a task.
    /// </summary>
    /// <param name="task">The id of the task.</param>
    /// <param name="number">Which run of the task it is.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The run. When this throws, the worker is not used again.</returns>
    Task<TaskRunRecord> RunAsync(string task, int number, CancellationToken cancellationToken);
}
