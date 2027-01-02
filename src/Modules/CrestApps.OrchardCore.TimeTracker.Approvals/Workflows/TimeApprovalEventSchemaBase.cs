using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Describes a time approval event.
/// </summary>
internal abstract class TimeApprovalEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
