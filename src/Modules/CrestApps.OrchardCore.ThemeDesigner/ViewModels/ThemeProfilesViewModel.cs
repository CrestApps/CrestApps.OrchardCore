using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The list of profiles.
/// </summary>
public class ThemeProfilesViewModel
{
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the profile the site shows, or <see langword="null"/>.
    /// </summary>
    public ThemeProfileSummary Published { get; set; }

    /// <summary>
    /// Gets or sets how many items the site has of its own, made outside the profiles.
    /// </summary>
    public int SiteItemCount { get; set; }

    public ActiveThemes Themes { get; set; }

    public AdminListContext<ThemeProfileSummary> List { get; set; }

    /// <summary>
    /// Gets or sets the designs a new profile can start with.
    /// </summary>
    public IReadOnlyList<ThemeStarterDesign> StarterDesigns { get; set; } = [];
}
