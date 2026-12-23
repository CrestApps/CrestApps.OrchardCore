using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the SearchFormPart, which renders a search form.
/// </summary>
public sealed class SearchFormPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "SearchFormPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("IndexName", RecipeStepSchemaBuilders.String().Description("The name of the index profile to search. When it is empty, the default index profile of the site is searched.")),
            ("Placeholder", RecipeStepSchemaBuilders.String().Description("The placeholder of the search input.")),
        ]);
}
