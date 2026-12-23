using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Inventory.Recipes;

/// <summary>
/// Describes <see cref="InventoryPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class InventoryPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(InventoryPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "How a product's stock is kept: whether it is counted at all, whether it may be sold when none is left, and when it counts as low. The counts themselves are stock items, one per variant, not part of the content item.",
            (nameof(InventoryPart.TrackInventory), Flag("Whether the product's stock is counted. A product that isn't counted can always be bought.")),
            (nameof(InventoryPart.AllowBackorder), Flag("Whether the product may be sold when none is left, as a backorder.")),
            (nameof(InventoryPart.LowStockThreshold), WholeNumber("How few available units count as low stock, or null for the site's default.", optional: true)),
            (nameof(InventoryPart.ReleaseDateUtc), UtcDateTime("When a product not out yet ships. With backorders allowed, buyers pre-order it until then while none are in stock.", optional: true)));
}
