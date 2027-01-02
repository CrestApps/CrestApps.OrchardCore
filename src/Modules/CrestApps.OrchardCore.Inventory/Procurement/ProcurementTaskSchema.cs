using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Describes a procurement task to CrestApps Recipes.
/// </summary>
internal abstract class ProcurementTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Procurement";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("RequisitionId", WorkflowActivitySchemaBuilders.String("The requisition's id, or ids separated by commas. A plain string that supports Liquid."));
    }
}
