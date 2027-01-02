using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a project type to its name and whether it is on.
/// </summary>
public sealed class ProjectTypeIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the type can be chosen.</summary>
    public bool Active { get; set; }
}
