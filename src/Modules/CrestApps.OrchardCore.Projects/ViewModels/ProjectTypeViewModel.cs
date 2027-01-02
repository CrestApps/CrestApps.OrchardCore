using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The editor of a project type.
/// </summary>
public class ProjectTypeViewModel
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets how new projects of the type are billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets the default template.</summary>
    public string DefaultTemplateId { get; set; }

    /// <summary>Gets or sets whether the type can be chosen.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets the templates to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Templates { get; set; } = [];
}
