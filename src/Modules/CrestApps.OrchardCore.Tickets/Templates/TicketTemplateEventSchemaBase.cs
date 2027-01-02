using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Templates;

internal abstract class TicketTemplateEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: TemplateId, Name, TicketType.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
