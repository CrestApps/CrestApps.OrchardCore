namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// What can be done at once to the chosen templates and site resources.
/// </summary>
public enum ThemeDesignBulkAction
{
    None,

    /// <summary>
    /// Review the draft's changes to them, to publish these together.
    /// </summary>
    Publish,

    /// <summary>
    /// Remove them in the draft.
    /// </summary>
    Remove,

    /// <summary>
    /// Drop the draft's changes to them.
    /// </summary>
    Drop,
}
