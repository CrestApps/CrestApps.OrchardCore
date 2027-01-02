using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// Describes an AI suggestion event to CrestApps Recipes.
/// </summary>
internal abstract class AISuggestionEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string InputText = " Input: SuggestionId, Kind, SubjectKind, SubjectId, UserId, Status, Confidence, Model and DecidedByUserId.";

    protected override string Category => "Artificial Intelligence";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
