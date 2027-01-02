namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// The constants of the Projects module.
/// </summary>
public static partial class ProjectsConstants
{
    /// <summary>
    /// The YesSql collection projects, tasks, types, templates and change orders are kept in.
    /// </summary>
    public const string CollectionName = "Projects";

    /// <summary>
    /// The most phases a project holds (decision D-08): phases live inside the project document.
    /// </summary>
    public const int MaxPhases = 50;

    /// <summary>
    /// The deepest phases nest, counting the top level as one.
    /// </summary>
    public const int MaxPhaseDepth = 5;

    /// <summary>
    /// The most baselines a project keeps.
    /// </summary>
    public const int MaxBaselines = 10;

    /// <summary>
    /// The share of the budget, in percent, at which a project tells its observers by default.
    /// </summary>
    public const int DefaultBudgetThresholdPercent = 80;

    /// <summary>
    /// The Time Tracker source of time logged on a project task; the source ref is the task's record
    /// (<c>ProjectTask:{id}</c>).
    /// </summary>
    public const string TimeSource = "ProjectTask";

    /// <summary>
    /// The prefix of the distributed lock a project's schedule, budget and status are changed under.
    /// </summary>
    public const string LockPrefix = "Projects.Project.";

    /// <summary>
    /// The board source of project tasks.
    /// </summary>
    public const string BoardSource = "ProjectTask";
}
