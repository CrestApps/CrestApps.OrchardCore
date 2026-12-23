using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the media token settings.
/// </summary>
public sealed class MediaTokenSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "MediaTokenSettings";

    /// <summary>
    /// Builds the schema for the media token settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("HashKey", RecipeStepSchemaBuilders.String().Description("The key that signs the media tokens, as a Base64 string. The site generates it, so omit it from recipes: a new value invalidates the media URLs already rendered.")),
                ],
                additionalProperties: false)
            .Description("Holds the key that signs the resizing tokens of media URLs.");
}
