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
    /// Gets or sets the theme or module file the template is started from, or <see langword="null"/>.
    /// </summary>
    public ThemeFileTemplate File { get; set; }

    public IShape Editor { get; set; }
}
