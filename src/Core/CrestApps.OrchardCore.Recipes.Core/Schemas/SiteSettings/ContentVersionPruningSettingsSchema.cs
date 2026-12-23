using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the content version pruning settings.
/// </summary>
public sealed class ContentVersionPruningSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "ContentVersionPruningSettings";

    /// <summary>
    /// Builds the schema for the content version pruning settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("RetentionDays", RecipeStepSchemaBuilders.Integer().Default(30).Description("The number of days after which versions that are neither the latest nor the published one are deleted.")),
                    ("VersionsToKeep", RecipeStepSchemaBuilders.Integer().Default(1).Description("The number of the most recent archived versions to keep per content item, whatever their age.")),
                    ("ContentTypes", RecipeStepSchemaBuilders.StringArray().Description("The content types to prune. When it is empty, no content type is pruned.")),
                    ("Disabled", RecipeStepSchemaBuilders.Boolean().Description("Whether the background task is disabled.")),
                ],
                additionalProperties: false)
            .Description("Configuration for the background task that deletes old versions of content items.");
}
