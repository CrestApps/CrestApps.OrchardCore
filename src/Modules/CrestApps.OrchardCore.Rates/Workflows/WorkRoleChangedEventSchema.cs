using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Describes <see cref="WorkRoleChangedEvent"/>.
/// </summary>
internal sealed class WorkRoleChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(WorkRoleChangedEvent);

    protected override string DisplayText => "Work Role Changed";

    protected override string Description => "Starts when a work role is added, changed or removed. Input: WorkRoleId, Code, Name, Active and Change (Created, Updated or Deleted).";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
