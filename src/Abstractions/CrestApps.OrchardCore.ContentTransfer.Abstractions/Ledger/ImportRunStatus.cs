namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Where an import run stands. The values are stored, so they never change.
/// </summary>
public enum ImportRunStatus
{
    /// <summary>
    /// The run waits to be picked up.
    /// </summary>
    Waiting = 0,

    /// <summary>
    /// The run is working.
    /// </summary>
    Running = 1,

    /// <summary>
    /// A person paused the run.
    /// </summary>
    Paused = 2,

    /// <summary>
    /// The run stopped itself because too many records failed or a step could not go on. It can be resumed.
    /// </summary>
    Stopped = 3,

    /// <summary>
    /// The run is finished.
    /// </summary>
    Completed = 4,

    /// <summary>
    /// A person ended the run before it was finished. What it carried stays.
    /// </summary>
    Canceled = 5,
}
