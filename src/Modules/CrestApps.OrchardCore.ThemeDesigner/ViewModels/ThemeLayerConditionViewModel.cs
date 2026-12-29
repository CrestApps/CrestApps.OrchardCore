using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page of one condition of a layer.
/// </summary>
public class ThemeLayerConditionViewModel
{
    /// <summary>
    /// Gets or sets the name of the layer.
    /// </summary>
    public string Layer { get; set; }

    /// <summary>
    /// Gets or sets the editor of the condition.
    /// </summary>
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the local address the page of the layer leads back to.
    /// </summary>
    public string ReturnUrl { get; set; }
}
