using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

/// <summary>
/// Finds the appearance profiles.
/// </summary>
public sealed class ThemeProfileIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile.
    /// </summary>
    public string Name { get; set; }
}
