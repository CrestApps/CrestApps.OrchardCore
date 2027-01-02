using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Describes <see cref="MoveChangeTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class MoveChangeTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(MoveChangeTask);

    protected override string DisplayText => "Move Change";

    protected override string Description => "Moves a change to a state a person could move it to: Assessment (submit), Scheduled, Implementing, Implemented, BackedOut, Review or Closed.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("TicketId", WorkflowActivitySchemaBuilders.String("The change's ticket id. A plain string that supports Liquid."));
        yield return ("State", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(ChangeStateMachine.ManualStates.Select(state => state.ToString()).ToArray()).Description("The state to move the change to."));
    }
}
