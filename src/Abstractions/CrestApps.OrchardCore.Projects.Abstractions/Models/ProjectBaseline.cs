namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A snapshot of a project's schedule, effort and budget, to compare the plan against later.
/// </summary>
public sealed class ProjectBaseline
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name, such as "Baseline 1".
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets when it was captured, in UTC.
    /// </summary>
    public DateTime CapturedUtc { get; set; }

    /// <summary>
    /// Gets or sets who captured it.
    /// </summary>
    public string CapturedBy { get; set; }

    /// <summary>
    /// Gets or sets the budget's hours when it was captured.
    /// </summary>
    public decimal BudgetHours { get; set; }

    /// <summary>
    /// Gets or sets the budget's amount when it was captured.
    /// </summary>
    public decimal BudgetAmount { get; set; }

    /// <summary>
    /// Gets or sets the end of the schedule when it was captured, in UTC.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets each task's dates and effort when it was captured.
    /// </summary>
    public List<ProjectBaselineTask> Tasks { get; set; } = [];
}
