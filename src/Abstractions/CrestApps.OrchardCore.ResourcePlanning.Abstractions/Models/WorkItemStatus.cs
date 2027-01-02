namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Where a work item stands, in the few states resource planning reads from every source.
/// </summary>
public enum WorkItemStatus
{
    /// <summary>Planned and not started.</summary>
    Planned,

    /// <summary>Being worked on.</summary>
    InProgress,

    /// <summary>Done: it no longer needs anyone's time.</summary>
    Done,

    /// <summary>Not going ahead: its allocations are released.</summary>
    Cancelled,
}
