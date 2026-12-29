using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// Which profile each designer works on and previews, by user identifier.
/// </summary>
public sealed class ThemeDesignUserStatesDocument : Document
{
    /// <summary>
    /// Gets or sets the states.
    /// </summary>
    public Dictionary<string, ThemeDesignUserState> Users { get; set; } = [];
}
