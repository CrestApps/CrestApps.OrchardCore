using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the user security settings.
/// </summary>
public sealed class UserSecuritySettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "UserSecuritySettings";

    /// <summary>
    /// Builds the schema for the user security settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("UseSiteTheme", RecipeStepSchemaBuilders.Boolean().Description("Whether the security pages, such as the setup of an authenticator app and the recovery codes, use the site theme instead of the admin theme.")),
                ],
                additionalProperties: false)
            .Description("Configuration for the pages where users manage their security.");
}
