using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The <c>StockHolds</c> step: holds stock for demands, such as purchase requisitions, through the inventory service, so
/// the units held stay in step with the stock items. Each hold asks for the units a demand holds of an item at a
/// location; only what isn't held yet is held, so running the step again holds nothing twice.
/// </summary>
/// <example>
/// <code>
/// { "name": "StockHolds", "Holds": [ { "Demand": "PurchaseRequisition:…", "StockItemId": "…", "LocationId": "default", "Quantity": 2 } ] }
/// </code>
/// </example>
internal sealed class StockHoldsRecipeStep : NamedRecipeStepHandler
{
    private readonly IInventoryService _inventory;

    internal readonly IStringLocalizer S;

    public StockHoldsRecipeStep(IInventoryService inventory, IStringLocalizer<StockHoldsRecipeStep> stringLocalizer)
        : base(InventoryConstants.StockHoldsRecipeStep)
    {
        _inventory = inventory;
        S = stringLocalizer;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var token in (context.Step["Holds"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var demandText = Text(token, "Demand");
            var stockItemId = Text(token, "StockItemId");
            var locationId = Text(token, "LocationId") ?? InventoryConstants.DefaultLocationId;
            var quantity = token["Quantity"] is JsonValue value && value.TryGetValue<int>(out var count) ? count : 0;

            if (!RecordRef.TryParse(demandText, out var demand) || string.IsNullOrEmpty(stockItemId) || quantity <= 0)
            {
                context.Errors.Add(S["A stock hold needs a demand (Kind:Id), a stock item and a quantity."]);

                continue;
            }

            var held = (await _inventory.ListForDemandAsync(demand))
                .Where(hold => hold.Status == StockReservationStatus.Held && hold.StockItemId == stockItemId && (hold.LocationId ?? InventoryConstants.DefaultLocationId) == locationId)
                .Sum(hold => hold.Quantity);

            if (held >= quantity)
            {
                continue;
            }

            var result = await _inventory.ReserveForDemandAsync(demand, stockItemId, locationId, quantity - held);

            if (!result.Succeeded)
            {
                context.Errors.Add(S["{0} units of {1} can't be held for {2}: {3}.", quantity - held, stockItemId, demandText, result.Error]);
            }
        }
    }

    private static string Text(JsonObject token, string name)
        => token[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
