namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A line of a project's budget.
/// </summary>
public sealed class ProjectBudgetLine
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the phase the line is for, or <see langword="null"/> for the whole project.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets what the money is for.
    /// </summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>
    /// Gets or sets what the line covers, for people.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the hours budgeted, for labor.
    /// </summary>
    public decimal Hours { get; set; }

    /// <summary>
    /// Gets or sets the amount budgeted, in the project's currency, at cost.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the change order that added the line, or <see langword="null"/>.
    /// </summary>
    public string ChangeOrderId { get; set; }
}
