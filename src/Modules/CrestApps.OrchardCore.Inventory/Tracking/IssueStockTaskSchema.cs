using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Describes <see cref="IssueStockTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class IssueStockTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(IssueStockTask);

    protected override string DisplayText => "Issue Stock";

    protected override string Description => "Issues units of a stock item, by serial number for a serialized item, to a customer.";

    protected override string Category => "Procurement";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("StockItemId", WorkflowActivitySchemaBuilders.String("The stock item's id. A plain string that supports Liquid."));
        yield return ("SerialNumbers", WorkflowActivitySchemaBuilders.String("The serial numbers, separated by commas, for a serialized item. Supports Liquid."));
        yield return ("Quantity", WorkflowActivitySchemaBuilders.String("How many units, for an item that isn't serialized. Supports Liquid."));
        yield return ("AccountId", WorkflowActivitySchemaBuilders.String("The customer account the units go to. Supports Liquid."));
    }
}
