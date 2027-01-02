namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A cost of a project from a cost source: approved time at cost, an approved expense, parts used.
/// </summary>
public sealed class ProjectCost
{
    /// <summary>
    /// Gets or sets the kind of record the cost comes from, such as <c>TimeEntry</c>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record the cost comes from.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the task the cost is on, or <see langword="null"/>.
    /// </summary>
    public string TaskId { get; set; }

    /// <summary>
    /// Gets or sets what the cost is for.
    /// </summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the day of the cost.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes of time, for labor.
    /// </summary>
    public int Minutes { get; set; }

    /// <summary>
    /// Gets or sets the amount at cost.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of the amount.
    /// </summary>
    public string Currency { get; set; }
}
