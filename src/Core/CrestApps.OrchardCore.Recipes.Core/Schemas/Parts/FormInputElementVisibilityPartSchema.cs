using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the FormInputElementVisibilityPart, which shows or hides a form input depending on other inputs.
/// </summary>
public sealed class FormInputElementVisibilityPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "FormInputElementVisibilityPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
    {
        var rule = RecipeStepSchemaBuilders.Object(
        [
            ("Field", RecipeStepSchemaBuilders.String().Description("The name of the input whose value is tested.")),
            ("Operator", RecipeStepSchemaBuilders.String().Enum("Is", "IsNot", "Empty", "NotEmpty", "Contains", "DoesNotContain", "StartsWith", "EndsWith", "GreaterThan", "LessThan").Description("How the value of the input is compared.")),
            ("Values", RecipeStepSchemaBuilders.StringArray().Description("The values to compare with.")),
            ("CaseSensitive", RecipeStepSchemaBuilders.Boolean().Description("Whether the comparison is case-sensitive.")),
        ]);

        var group = RecipeStepSchemaBuilders.Object(
        [
            ("Rules", RecipeStepSchemaBuilders.Array(rule).Description("The rules of the group. All of them must match.")),
        ]);

        return RecipeStepSchemaBuilders.Object(
        [
            ("Action", RecipeStepSchemaBuilders.String().Enum("None", "Show", "Hide").Default("None").Description("What happens to the input when a group matches.")),
            ("Groups", RecipeStepSchemaBuilders.Array(group).Description("The groups of rules. One matching group is enough.")),
        ]);
    }
}
