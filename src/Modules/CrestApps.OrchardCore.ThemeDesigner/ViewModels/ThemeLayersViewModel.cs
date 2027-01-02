using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The list of the site's layers.
/// </summary>
public class ThemeLayersViewModel
{
    /// <summary>
    /// Gets or sets the text to find in the names and descriptions.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the layers.
    /// </summary>
    public AdminListContext<ThemeLayer> List { get; set; }
}
