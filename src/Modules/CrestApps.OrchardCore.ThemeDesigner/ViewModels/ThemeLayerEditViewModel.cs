using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The fields of a layer of a profile, besides its conditions.
/// </summary>
public class ThemeLayerEditViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the layer is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the layer is being added.
    /// </summary>
    [BindNever]
    public bool IsNew { get; set; }
}
