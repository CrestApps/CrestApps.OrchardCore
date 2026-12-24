using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the InputPart, which renders a form input.
/// </summary>
public sealed class InputPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "InputPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Type", RecipeStepSchemaBuilders.String().Examples("text", "number", "email", "tel", "date", "time", "color", "range", "file", "hidden", "password", "checkbox", "submit").Description("The type attribute of the input.")),
            ("DefaultValue", RecipeStepSchemaBuilders.String().Description("The initial value of the input.")),
            ("Placeholder", RecipeStepSchemaBuilders.String().Description("The placeholder of the input.")),
        ]);
}
