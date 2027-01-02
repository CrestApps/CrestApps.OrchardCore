using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A template file, next to the template that takes its place.
/// </summary>
public class ThemeFileTemplateViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeFileTemplate File { get; set; }

    /// <summary>
    /// Gets or sets the profile's template by the same name, else the site's own, else <see langword="null"/>.
    /// </summary>
    public ThemeProfileItem Template { get; set; }
}
