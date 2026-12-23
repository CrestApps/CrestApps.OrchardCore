using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the FacebookPluginPart, which renders a Facebook social plugin.
/// </summary>
public sealed class FacebookPluginPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "FacebookPluginPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("FacebookPluginPartSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Liquid", RecipeStepSchemaBuilders.String().Description("The default Liquid template of the plugin.")),
                ],
                additionalProperties: false)),
        ]);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Liquid", RecipeStepSchemaBuilders.String().Description("The Liquid template that renders the plugin.")),
        ]);
}
