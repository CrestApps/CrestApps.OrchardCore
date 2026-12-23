using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the SelectPart, which renders a list of choices in a form.
/// </summary>
public sealed class SelectPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "SelectPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Options", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                [
                    ("Text", RecipeStepSchemaBuilders.String().Description("The text of the option.")),
                    ("Value", RecipeStepSchemaBuilders.String().Description("The value of the option.")),
                ])).Description("The options of the list.")),
            ("DefaultValue", RecipeStepSchemaBuilders.String().Description("The value selected at first.")),
            ("Editor", RecipeStepSchemaBuilders.String().Enum("Dropdown", "Checkbox", "Radio").Description("How the options are rendered.")),
        ]);
}
