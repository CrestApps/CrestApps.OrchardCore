using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The history of a template or site resource.
/// </summary>
public class ThemeDesignHistoryViewModel
{
    public ThemeDesignChangeKind Kind { get; set; }

    public string Name { get; set; }

    public ThemeDesignHistoryPage Page { get; set; }

    public bool InDraft { get; set; }

    public AdminListContext<ThemeDesignVersionSummary> List { get; set; }
}
