using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the TaxonomyPart, which holds the terms of a taxonomy.
/// </summary>
public sealed class TaxonomyPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "TaxonomyPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("TermContentType", RecipeStepSchemaBuilders.String().Description("The content type of the terms.")),
            ("Terms", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object([("ContentType", RecipeStepSchemaBuilders.String().Description("The content type of the item."))], ["ContentType"])).Description("The terms, as content items of the term content type. Nested terms go in the 'Terms' property of their parent term.")),
        ]);
}
