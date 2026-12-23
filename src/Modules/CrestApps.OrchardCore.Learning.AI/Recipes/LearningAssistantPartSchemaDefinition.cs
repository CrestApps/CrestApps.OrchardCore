using CrestApps.OrchardCore.Learning.AI.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.AI.Recipes;

/// <summary>
/// Describes <see cref="LearningAssistantPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class LearningAssistantPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(LearningAssistantPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The learning assistant switch of a course. It is off until an author turns it on; while it is off, the tutor retrieves nothing from the course.",
            (nameof(LearningAssistantPart.Enabled), Flag("Whether the tutor may answer the course's learners from its lessons.")));
}
