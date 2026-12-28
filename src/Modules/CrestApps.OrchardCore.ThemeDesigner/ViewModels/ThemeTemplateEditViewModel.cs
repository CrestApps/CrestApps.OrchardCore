using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A template as its editor shows it.
/// </summary>
public class ThemeTemplateEditViewModel
{
    /// <summary>
    /// Gets or sets the shape the template renders.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the template is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the Liquid.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets whether it is a front-end or an admin template.
    /// </summary>
    [BindNever]
    public ThemeDesignChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether the template is being added.
    /// </summary>
    [BindNever]
    public bool IsNew { get; set; }
}
