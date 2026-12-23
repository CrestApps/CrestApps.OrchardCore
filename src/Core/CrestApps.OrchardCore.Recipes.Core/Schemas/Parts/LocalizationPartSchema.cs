using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the LocalizationPart, which relates the translations of a content item.
/// </summary>
public sealed class LocalizationPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "LocalizationPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("LocalizationSet", RecipeStepSchemaBuilders.String().Description("The identifier shared by the translations of the content item.")),
            ("Culture", RecipeStepSchemaBuilders.String().Description("The culture of the content item, for example 'en-US'.")),
        ]);
}
