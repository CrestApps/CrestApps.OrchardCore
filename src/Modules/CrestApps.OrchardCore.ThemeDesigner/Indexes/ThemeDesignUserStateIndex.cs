using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

/// <summary>
/// Finds what a designer is doing.
/// </summary>
public sealed class ThemeDesignUserStateIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the identifier of the user.
    /// </summary>
    public string UserId { get; set; }
}
