using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// The editor of a change order.
/// </summary>
public class ChangeOrderViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets what changes and why.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the budget category.</summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>Gets or sets the effort the change adds, in hours.</summary>
    public decimal EffortHours { get; set; }

    /// <summary>Gets or sets the amount the change adds to the budget.</summary>
    public decimal AmountDelta { get; set; }

    /// <summary>Gets or sets the project's currency.</summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>Gets or sets whether the amount is shown.</summary>
    [BindNever]
    public bool ShowAmount { get; set; }

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];
}
