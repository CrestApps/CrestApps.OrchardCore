using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The list of appearance customizations.
/// </summary>
public class ThemeDesignerIndexViewModel
{
    public string Search { get; set; }

    public ThemeDesignItemType? Type { get; set; }

    public ThemeDesignItemShow Show { get; set; }

    public ThemeDesignDraft Draft { get; set; }

    public ActiveThemes Themes { get; set; }

    public IReadOnlyList<ThemeDesignChangeKind> AddableKinds { get; set; } = [];

    public AdminListContext<ThemeDesignItem> List { get; set; }
}
