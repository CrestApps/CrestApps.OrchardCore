using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the SitemapPart, which overrides the sitemap entry of a content item.
/// </summary>
public sealed class SitemapPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "SitemapPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("OverrideSitemapConfig", RecipeStepSchemaBuilders.Boolean().Description("Whether the values of the part replace those of the sitemap source.")),
            ("ChangeFrequency", RecipeStepSchemaBuilders.String().Enum("Always", "Hourly", "Daily", "Weekly", "Monthly", "Yearly", "Never").Default("Daily").Description("How often the content item is likely to change.")),
            ("Priority", RecipeStepSchemaBuilders.Integer().Minimum(0).Maximum(10).Default(5).Description("The priority of the content item, from 0 to 10. It is written to the sitemap divided by 10.")),
            ("Exclude", RecipeStepSchemaBuilders.Boolean().Description("Whether the content item is left out of the sitemaps.")),
        ]);
}
