using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.KnowledgeBase.Recipes;

/// <summary>
/// Describes <see cref="KnowledgeCategoryGovernancePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class KnowledgeCategoryGovernancePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(KnowledgeCategoryGovernancePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Whether the articles of a knowledge base category, and of the categories under it, are approved before they are published.",
            (nameof(KnowledgeCategoryGovernancePart.RequiresApproval), Flag("Whether publishing an article of the category needs approval.")));
}
