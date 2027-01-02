namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// Where a project stands. Planning → Active ⇄ OnHold → Completed → Closed; Cancelled from Planning, Active or OnHold.
/// </summary>
public enum ProjectStatus
{
    /// <summary>Being planned: no time is logged yet.</summary>
    Planning,

    /// <summary>Work is under way.</summary>
    Active,

    /// <summary>Paused.</summary>
    OnHold,

    /// <summary>The work is done; it waits to be closed.</summary>
    Completed,

    /// <summary>Closed: no more time, tasks or changes.</summary>
    Closed,

    /// <summary>Stopped before it was done.</summary>
    Cancelled,
}
