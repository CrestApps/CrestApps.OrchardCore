using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Rates.Core.Indexes;

/// <summary>
/// Maps a work role to its code, name and whether it is on, for lookups by code and the list.
/// </summary>
public sealed class WorkRoleIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the code, upper case.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the role can be chosen.
    /// </summary>
    public bool Active { get; set; }
}
