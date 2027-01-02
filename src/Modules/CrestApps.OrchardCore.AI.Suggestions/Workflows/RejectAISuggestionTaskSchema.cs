using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class RejectAISuggestionTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RejectAISuggestionTask);

    protected override string Category => "Artificial Intelligence";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected override string DisplayText => "Reject AI Suggestion";

    protected override string Description => "Rejects a pending AI suggestion.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Suggestion", WorkflowActivitySchemaBuilders.String("The suggestion's id. A plain string that supports Liquid.")),
            ("Reason", WorkflowActivitySchemaBuilders.String("Why. A plain string that supports Liquid.")),
        ];
}
