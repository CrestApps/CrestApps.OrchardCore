using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a project template to its name, type and whether it is on.
/// </summary>
public sealed class ProjectTemplateIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the project type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets whether the template can be chosen.</summary>
    public bool Active { get; set; }
}
