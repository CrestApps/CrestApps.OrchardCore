using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the TextAreaPart, which renders a multiline form input.
/// </summary>
public sealed class TextAreaPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "TextAreaPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("DefaultValue", RecipeStepSchemaBuilders.String().Description("The initial value of the input.")),
            ("Placeholder", RecipeStepSchemaBuilders.String().Description("The placeholder of the input.")),
            ("Rows", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Description("The number of visible rows.")),
        ]);
}
