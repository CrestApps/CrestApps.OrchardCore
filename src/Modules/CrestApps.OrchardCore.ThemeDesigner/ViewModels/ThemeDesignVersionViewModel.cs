using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// One version of a template or site resource beside what is live.
/// </summary>
public class ThemeDesignVersionViewModel
{
    public ThemeDesignVersion Version { get; set; }

    public ThemeDesignSourceViewModel Source { get; set; }

    public ThemeDesignSourceViewModel Live { get; set; }
}
