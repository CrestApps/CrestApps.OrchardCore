using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The template files of the themes and modules.
/// </summary>
public class ThemeFileTemplatesViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public string Search { get; set; }

    public AdminListContext<ThemeFileTemplate> List { get; set; }
}
