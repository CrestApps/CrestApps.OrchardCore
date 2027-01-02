using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Creates or updates serial numbers and lots, matched by id. Import the stock items first.
/// </summary>
internal sealed class TrackedUnitsRecipeStep : CatalogRecipeStep<TrackedUnit>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Units";

    public TrackedUnitsRecipeStep(ICatalogManager<TrackedUnit> manager)
        : base(InventoryConstants.TrackedUnitsRecipeStep, EntriesName, manager)
    {
    }
}
