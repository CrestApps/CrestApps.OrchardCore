namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// How a task depends on another.
/// </summary>
public enum ProjectDependencyType
{
    /// <summary>The task starts after the other finishes (FS).</summary>
    FinishToStart,

    /// <summary>The task starts after the other starts (SS).</summary>
    StartToStart,

    /// <summary>The task finishes after the other finishes (FF).</summary>
    FinishToFinish,

    /// <summary>The task finishes after the other starts (SF).</summary>
    StartToFinish,
}
