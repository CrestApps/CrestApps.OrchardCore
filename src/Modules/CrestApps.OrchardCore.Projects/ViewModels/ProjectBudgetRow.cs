using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A budget row of the editor.
/// </summary>
public class ProjectBudgetRow
{
    /// <summary>Gets or sets the line's id; empty for a new row.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the category.</summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>Gets or sets what the line covers; a row without hours or an amount is left out.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the amount, at cost.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the change order that made the line, kept as it is.</summary>
    public string ChangeOrderId { get; set; }
}
