using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page of one condition of a layer.
/// </summary>
public class ThemeLayerConditionViewModel
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the layer.
    /// </summary>
    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the editor of the condition.
    /// </summary>
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the local address the editor of the layer leads back to.
    /// </summary>
    public string ReturnUrl { get; set; }
}
