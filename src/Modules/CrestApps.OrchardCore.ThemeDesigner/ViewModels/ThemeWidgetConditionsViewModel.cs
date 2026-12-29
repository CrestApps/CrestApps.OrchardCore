using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The pages that say when a widget shows.
/// </summary>
public class ThemeWidgetConditionsViewModel
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the widget.
    /// </summary>
    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the group all conditions are in.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the shape of the conditions, or <see langword="null"/> when there are none.
    /// </summary>
    public IShape Rule { get; set; }

    /// <summary>
    /// Gets the shapes of the conditions that can be added, by name.
    /// </summary>
    public Dictionary<string, dynamic> Thumbnails { get; } = [];

    /// <summary>
    /// Gets or sets the editor of one condition.
    /// </summary>
    public IShape Editor { get; set; }
}
