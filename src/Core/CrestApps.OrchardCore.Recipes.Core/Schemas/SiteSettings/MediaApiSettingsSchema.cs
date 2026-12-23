using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the Media API settings.
/// </summary>
public sealed class MediaApiSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "MediaApiSettings";

    /// <summary>
    /// Builds the schema for the Media API settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("AuthenticationScheme", RecipeStepSchemaBuilders.String().Enum("Cookie", "Bearer").Default("Cookie").Description("How requests are authenticated: 'Cookie' uses the admin cookie, 'Bearer' uses OAuth 2 tokens and requires the OpenID token validation feature.")),
                ],
                additionalProperties: false)
            .Description("Configuration for the Media API and the upload endpoint.");
}
