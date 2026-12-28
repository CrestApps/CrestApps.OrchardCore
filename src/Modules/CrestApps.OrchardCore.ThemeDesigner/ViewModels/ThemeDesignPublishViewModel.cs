using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The review of what publishing would do.
/// </summary>
public class ThemeDesignPublishViewModel
{
    /// <summary>
    /// Gets or sets the keys of the chosen changes, or an empty array for the whole draft.
    /// </summary>
    public string[] Keys { get; set; } = [];

    public ThemeDesignPublishPlan Plan { get; set; }
}
