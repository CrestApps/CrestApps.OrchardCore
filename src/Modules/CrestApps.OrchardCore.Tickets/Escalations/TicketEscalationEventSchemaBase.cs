using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Escalations;

internal abstract class TicketEscalationEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
