using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the FormElementLabelPart, which gives a form element a label.
/// </summary>
public sealed class FormElementLabelPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "FormElementLabelPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Option", RecipeStepSchemaBuilders.String().Enum("None", "Standard", "ScreenReaders").Description("How the label is rendered: not at all, as a standard label, or for screen readers only.")),
            ("Label", RecipeStepSchemaBuilders.String().Description("The text of the label.")),
        ]);
}
