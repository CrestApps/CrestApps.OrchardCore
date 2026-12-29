using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A published version of a profile, and how it differs from the profile now.
/// </summary>
public class ThemeProfileVersionViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileVersion Version { get; set; }

    public bool IsLive { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile that publishing the version takes down, if any.
    /// </summary>
    public string UnpublishedName { get; set; }

    /// <summary>
    /// Gets or sets what restoring the version does to the profile.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets everything the version holds.
    /// </summary>
    public AdminListContext<ThemeProfileVersionItem> List { get; set; }
}
