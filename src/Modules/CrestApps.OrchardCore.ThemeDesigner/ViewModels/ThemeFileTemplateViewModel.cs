using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The source of a template file, beside the live template that takes its place.
/// </summary>
public class ThemeFileTemplateViewModel
{
    public ThemeFileTemplate File { get; set; }

    public ThemeDesignSourceViewModel Live { get; set; }
}
