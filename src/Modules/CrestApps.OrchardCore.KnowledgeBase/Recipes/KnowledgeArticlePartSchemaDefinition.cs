using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.KnowledgeBase.Recipes;

/// <summary>
/// Describes <see cref="KnowledgeArticlePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class KnowledgeArticlePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(KnowledgeArticlePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What makes a content item a help article: its summary and what readers said about it.",
            (nameof(KnowledgeArticlePart.Summary), Text("The short summary shown in lists, searches and suggestions.")),
            (nameof(KnowledgeArticlePart.HelpfulCount), WholeNumber("How many readers said it helped.")),
            (nameof(KnowledgeArticlePart.NotHelpfulCount), WholeNumber("How many readers said it didn't help.")));
}
