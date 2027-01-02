using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The published versions of a profile.
/// </summary>
public class ThemeProfileVersionsViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public AdminListContext<ThemeProfileVersionSummary> List { get; set; }
}
