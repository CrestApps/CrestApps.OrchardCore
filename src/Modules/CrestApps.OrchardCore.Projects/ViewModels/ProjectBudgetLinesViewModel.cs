using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The budget card of the project and template editors: the lines, then empty rows to add more.
/// </summary>
public class ProjectBudgetLinesViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectBudgetRow> Lines { get; set; } = [];

    /// <summary>Gets or sets the share of the budget, in percent, at which the project's observers are told.</summary>
    public int BudgetThresholdPercent { get; set; }

    /// <summary>Gets or sets whether the threshold is shown (projects have one, templates don't).</summary>
    [BindNever]
    public bool ShowThreshold { get; set; }

    /// <summary>Gets or sets the currency, shown beside the amounts.</summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];
}
