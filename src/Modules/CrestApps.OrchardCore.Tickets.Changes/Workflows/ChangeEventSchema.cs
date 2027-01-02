using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Describes a change event to CrestApps Recipes.
/// </summary>
internal abstract class ChangeEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = "Input: TicketId, Number, DeskId, ChangeType, Risk, From, State and ApprovalOutcome.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
