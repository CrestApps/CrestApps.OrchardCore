using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Describes a procurement event to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string RequisitionInput = "Input: RequisitionId, Number, Title, Status, PreviousStatus, Demand, AccountId, Currency, Total and PurchaseOrderIds.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
