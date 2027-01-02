using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Tickets.Changes.ViewModels;

/// <summary>
/// The change list and the standard change template list.
/// </summary>
public class ChangesListViewModel
{
    /// <summary>
    /// Gets or sets the search text, a number or words of the subject.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the state filter.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the type filter.
    /// </summary>
    public string Type { get; set; }

    /// <summary>
    /// Gets or sets whether the list shows standard change templates.
    /// </summary>
    [BindNever]
    public bool Templates { get; set; }

    /// <summary>
    /// Gets or sets the change ticket types a person may open a change of.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> ChangeTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}
