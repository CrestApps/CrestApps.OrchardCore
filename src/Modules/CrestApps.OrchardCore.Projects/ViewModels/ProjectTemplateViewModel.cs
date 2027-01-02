using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The general card of the template editor.
/// </summary>
public class ProjectTemplateViewModel
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the project type of the projects made from it.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets how projects made from it are billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets whether the template can be chosen.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets the types to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];
}
