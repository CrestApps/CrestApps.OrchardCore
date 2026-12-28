using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page that adds a template or site resource to the draft, or changes it there.
/// </summary>
public class ThemeDesignEditViewModel
{
    public ThemeDesignItemType Type { get; set; }

    public ThemeDesignChangeKind Kind { get; set; }

    public string Name { get; set; }

    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets what was published and in the draft when the page was opened, to notice a newer version on save.
    /// </summary>
    public string Version { get; set; }

    public IShape Editor { get; set; }
}
