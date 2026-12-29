using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page that adds an item to a profile, or changes it there.
/// </summary>
public class ThemeProfileItemEditViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileItemSource Source { get; set; }

    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the name the stored item has.
    /// </summary>
    public string Name { get; set; }

    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets the revision of the stored item the page was opened with.
    /// </summary>
    public string Revision { get; set; }

    /// <summary>
    /// Gets or sets whether someone else changed the item after the page was opened.
    /// </summary>
    public bool HasConflict { get; set; }

    /// <summary>
    /// Gets or sets the theme or module file the template is started from, or <see langword="null"/>.
    /// </summary>
    public ThemeFileTemplate File { get; set; }

    /// <summary>
    /// Gets or sets the local address the page leads back to, or <see langword="null"/> for the page of the profile.
    /// </summary>
    public string ReturnUrl { get; set; }

    public IShape Editor { get; set; }
}
