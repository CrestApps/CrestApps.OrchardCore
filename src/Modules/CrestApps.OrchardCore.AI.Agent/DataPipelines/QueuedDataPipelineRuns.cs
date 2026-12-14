namespace CrestApps.OrchardCore.AI.Agent.DataPipelines;

/// <summary>
/// The data pipeline runs queued in the current scope. Orchard Core saves a queued run, and starts it, once the scope
/// ends: in a chat, when the reply ends. Until then the run stays Queued, so reading it again in the same reply can't
/// show how it went, and a model that waits for it never stops.
/// </summary>
internal sealed class QueuedDataPipelineRuns
{
    private readonly HashSet<string> _runIds = new(StringComparer.Ordinal);

    /// <summary>
    /// Records a run queued in this scope.
    /// </summary>
    /// <param name="runId">The run's identifier.</param>
    public void Add(string runId)
    {
        if (!string.IsNullOrEmpty(runId))
        {
            _runIds.Add(runId);
        }
    }

    /// <summary>
    /// Tells whether a run was queued in this scope, so it has not started yet.
    /// </summary>
    /// <param name="runId">The run's identifier.</param>
    /// <returns><see langword="true"/> when the run was queued in this scope.</returns>
    public bool Contains(string runId)
        => !string.IsNullOrEmpty(runId) && _runIds.Contains(runId);
}
