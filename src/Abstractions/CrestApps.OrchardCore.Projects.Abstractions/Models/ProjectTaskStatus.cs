namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// Where a task stands. NotStarted → InProgress → Completed; Blocked and Cancelled from any open status.
/// </summary>
public enum ProjectTaskStatus
{
    /// <summary>Not started.</summary>
    NotStarted,

    /// <summary>Being worked on.</summary>
    InProgress,

    /// <summary>Waiting on something.</summary>
    Blocked,

    /// <summary>Done.</summary>
    Completed,

    /// <summary>Not to be done.</summary>
    Cancelled,
}
