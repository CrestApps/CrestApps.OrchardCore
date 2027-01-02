using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Recurring;

internal abstract class RecurringTicketEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
