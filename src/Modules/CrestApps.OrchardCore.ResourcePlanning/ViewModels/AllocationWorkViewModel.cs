using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The work an allocation is for.
/// </summary>
public class AllocationWorkViewModel
{
    /// <summary>Gets or sets the work, as Kind:Id, or empty for time held without work.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets a note.</summary>
    public string Notes { get; set; }

    /// <summary>Gets or sets the chosen work's name, for the picker.</summary>
    [BindNever]
    public string WorkItemText { get; set; }
}
