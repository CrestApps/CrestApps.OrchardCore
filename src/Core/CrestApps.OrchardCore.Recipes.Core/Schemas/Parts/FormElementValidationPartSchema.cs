using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the FormElementValidationPart, which shows the validation message of a form element.
/// </summary>
public sealed class FormElementValidationPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "FormElementValidationPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Option", RecipeStepSchemaBuilders.String().Enum("None", "Standard").Description("Whether the validation message of the element is rendered.")),
        ]);
}
