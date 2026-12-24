using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the content quick navigation settings.
/// </summary>
public sealed class ContentQuickNavigationSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "ContentQuickNavigationSettings";

    /// <summary>
    /// Builds the schema for the content quick navigation settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("MaxItems", RecipeStepSchemaBuilders.Integer().Minimum(1).Default(50).Description("The maximum number of recently modified content items to consider. The limit applies before the edit permissions of the user are checked.")),
                ],
                additionalProperties: false)
            .Description("Configuration for the recent content items listed in the quick navigation palette.");
}
