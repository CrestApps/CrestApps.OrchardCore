namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// What happened to a time entry, for observers.
/// </summary>
public enum TimeEntryChangeKind
{
    /// <summary>
    /// It was recorded.
    /// </summary>
    Created,

    /// <summary>
    /// It ended, when the person switched stage or clocked out.
    /// </summary>
    Ended,

    /// <summary>
    /// Someone changed it.
    /// </summary>
    Edited,

    /// <summary>
    /// Someone removed it.
    /// </summary>
    Deleted,
}
