using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.KnowledgeBase.Recipes;

/// <summary>
/// Describes <see cref="RelatedArticlesPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class RelatedArticlesPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(RelatedArticlesPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "On an article's page, other articles about the same thing, as a widget.",
            (nameof(RelatedArticlesPart.Count), WholeNumber("How many articles to list.")));
}
