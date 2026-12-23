using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the debug settings.
/// </summary>
public sealed class DebugSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "DebugSettings";

    /// <summary>
    /// Builds the schema for the debug settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("WriteShapeDebugInformation", RecipeStepSchemaBuilders.Boolean().Description("Whether the pages include debug information about the shapes they render.")),
                ],
                additionalProperties: false)
            .Description("Configuration for debugging the tenant.");
}
