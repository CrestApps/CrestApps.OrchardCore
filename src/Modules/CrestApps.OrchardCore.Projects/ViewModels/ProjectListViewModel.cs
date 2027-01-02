using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The project list.
/// </summary>
public class ProjectListViewModel
{
    /// <summary>Gets or sets the search text.</summary>
    public string Search { get; set; }

    /// <summary>Gets or sets the status filter.</summary>
    public ProjectStatus? Status { get; set; }

    /// <summary>Gets or sets whether to show only the viewer's own projects.</summary>
    public bool Mine { get; set; }

    /// <summary>Gets or sets the rows.</summary>
    [BindNever]
    public AdminListContext List { get; set; }

    /// <summary>Gets or sets whether the viewer may add projects.</summary>
    [BindNever]
    public bool CanCreate { get; set; }

    /// <summary>Gets or sets the templates new projects can be made from.</summary>
    [BindNever]
    public IReadOnlyList<ProjectTemplate> Templates { get; set; } = [];
}
