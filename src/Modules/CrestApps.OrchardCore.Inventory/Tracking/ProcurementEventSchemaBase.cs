using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Describes a tracking event to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string UnitInput = "Input: UnitId, StockItemId, Kind, Number, Status, LocationId, Remaining, PurchaseOrderId, AssetId, IssuedFor and AccountId.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
