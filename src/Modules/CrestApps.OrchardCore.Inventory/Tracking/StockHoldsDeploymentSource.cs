using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.Deployment;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Writes the stock held for demands into a deployment plan's recipe.
/// </summary>
internal sealed class StockHoldsDeploymentSource : DeploymentSourceBase<StockHoldsDeploymentStep>
{
    private const int MaxHolds = 10_000;

    private readonly ISession _session;

    public StockHoldsDeploymentSource(ISession session)
    {
        _session = session;
    }

    protected override async Task ProcessAsync(StockHoldsDeploymentStep step, DeploymentPlanResult result)
    {
        var holds = await _session.Query<StockReservation, StockReservationIndex>(index => index.Demand != null && index.Status == StockReservationStatus.Held, collection: InventoryConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(MaxHolds)
            .ListAsync();
        var items = new JsonArray();

        foreach (var group in holds.GroupBy(hold => (hold.Demand, hold.StockItemId, LocationId: hold.LocationId ?? InventoryConstants.DefaultLocationId)))
        {
            items.Add(new JsonObject
            {
                ["Demand"] = group.Key.Demand,
                ["StockItemId"] = group.Key.StockItemId,
                ["LocationId"] = group.Key.LocationId,
                ["Quantity"] = group.Sum(hold => hold.Quantity),
            });
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = StockHoldsDeploymentStep.Name,
            ["Holds"] = items,
        });
    }
}
