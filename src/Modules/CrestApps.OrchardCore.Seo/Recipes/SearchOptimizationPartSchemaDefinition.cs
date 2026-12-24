using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Seo.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Seo.Recipes;

/// <summary>
/// Describes the <see cref="SearchOptimizationPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class SearchOptimizationPartSchemaDefinition : PartSchemaDefinitionBase
{
    public override string Name => nameof(SearchOptimizationPart);

    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                (nameof(SearchOptimizationPart.FocusKeyphrase), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The phrase people search for that the page should be found for.")),
                (nameof(SearchOptimizationPart.RelatedKeyphrases), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("Other phrases the page should be found for.")),
                (nameof(SearchOptimizationPart.TargetQuestions), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The questions the page answers, as people ask them.")),
                (nameof(SearchOptimizationPart.Cornerstone), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether the page is one of the site's most important pages.")),
                (nameof(SearchOptimizationPart.ExcludeFromAI), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether the page is left out of llms.txt, its Markdown version and IndexNow.")),
                (nameof(SearchOptimizationPart.ExcludeFromAudits), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether the page is left out of the SEO audits.")))
            .AdditionalProperties(true);
}
