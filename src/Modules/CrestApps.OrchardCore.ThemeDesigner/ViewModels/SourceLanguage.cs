using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// Tells the code editor what an item is written in.
/// </summary>
public static class SourceLanguage
{
    /// <summary>
    /// Gets the language of an item's source, as the code editor calls it.
    /// </summary>
    /// <param name="item">The item.</param>
    public static string Get(ThemeProfileItem item)
        => item.Kind switch
        {
            ThemeProfileItemKinds.Stylesheet => "css",
            ThemeProfileItemKinds.Script => "javascript",
            ThemeProfileItemKinds.Widget => "json",
            _ => "liquid",
        };
}
