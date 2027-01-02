using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The tasks card of the template editor: the tasks, then empty rows to add more.
/// </summary>
public class ProjectTemplateTasksViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectTemplateTaskRow> Tasks { get; set; } = [];

    /// <summary>Gets or sets the dependencies, one row per task and predecessor.</summary>
    public List<ProjectTemplateDependencyRow> Dependencies { get; set; } = [];

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];

    /// <summary>Gets or sets the work roles to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];
}
