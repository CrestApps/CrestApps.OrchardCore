using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the OpenAPI settings.
/// </summary>
public sealed class OpenApiSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "OpenApiSettings";

    /// <summary>
    /// Builds the schema for the OpenAPI settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => RecipeStepSchemaBuilders.Object(
                [
                    ("AllowAnonymousSchemaAccess", RecipeStepSchemaBuilders.Boolean().Description("Whether the OpenAPI schema endpoints can be read without signing in. When false, they require the 'ViewOpenApiContent' permission.")),
                ],
                additionalProperties: false)
            .Description("Configuration for the OpenAPI endpoints.");
}
