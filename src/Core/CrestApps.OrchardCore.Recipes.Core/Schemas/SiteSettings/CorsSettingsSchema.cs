using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the CORS settings.
/// </summary>
public sealed class CorsSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "CorsSettings";

    /// <summary>
    /// Builds the schema for the CORS settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
    {
        var policy = RecipeStepSchemaBuilders.Object(
            [
                ("Name", RecipeStepSchemaBuilders.String().Description("The unique name of the policy.")),
                ("IsDefaultPolicy", RecipeStepSchemaBuilders.Boolean().Description("Whether the policy applies to every request that names no policy.")),
                ("AllowAnyOrigin", RecipeStepSchemaBuilders.Boolean().Description("Whether any origin is allowed. It can't be combined with AllowCredentials.")),
                ("AllowedOrigins", RecipeStepSchemaBuilders.StringArray().Description("The allowed origins when AllowAnyOrigin is false, for example 'https://www.example.com'.")),
                ("AllowAnyHeader", RecipeStepSchemaBuilders.Boolean().Description("Whether any request header is allowed.")),
                ("AllowedHeaders", RecipeStepSchemaBuilders.StringArray().Description("The allowed request headers when AllowAnyHeader is false.")),
                ("AllowAnyMethod", RecipeStepSchemaBuilders.Boolean().Description("Whether any HTTP method is allowed.")),
                ("AllowedMethods", RecipeStepSchemaBuilders.StringArray().Description("The allowed HTTP methods when AllowAnyMethod is false.")),
                ("AllowCredentials", RecipeStepSchemaBuilders.Boolean().Description("Whether cookies and other credentials are allowed.")),
                ("ExposedHeaders", RecipeStepSchemaBuilders.StringArray().Description("The response headers that scripts of the origin can read.")),
            ],
            requiredProperties: ["Name"],
            additionalProperties: false);

        return RecipeStepSchemaBuilders.Object(
                [
                    ("Policies", RecipeStepSchemaBuilders.Array(policy).Description("The CORS policies of the tenant.")),
                ],
                additionalProperties: false)
            .Description("Configuration for cross-origin resource sharing (CORS).");
    }
}
