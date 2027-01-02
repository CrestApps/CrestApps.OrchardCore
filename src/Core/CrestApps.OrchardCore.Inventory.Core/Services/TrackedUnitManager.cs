using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Manages tracked units, so their handlers stamp and check them.
/// </summary>
public sealed class TrackedUnitManager : CatalogManager<TrackedUnit>
{
    public TrackedUnitManager(TrackedUnitStore store, IEnumerable<ICatalogEntryHandler<TrackedUnit>> handlers, ILogger<CatalogManager<TrackedUnit>> logger)
        : base(store, handlers, logger)
    {
    }
}
