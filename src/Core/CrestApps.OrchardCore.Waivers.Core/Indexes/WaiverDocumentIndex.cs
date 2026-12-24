using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Waivers.Core.Indexes;

/// <summary>
/// Indexes waiver documents by name and by whether they are in use.
/// </summary>
public sealed class WaiverDocumentIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the document is in use.
    /// </summary>
    public bool IsActive { get; set; }
}
