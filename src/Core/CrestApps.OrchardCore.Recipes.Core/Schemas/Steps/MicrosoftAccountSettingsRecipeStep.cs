using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Represents the microsoft account settings recipe step.
/// </summary>
public sealed class MicrosoftAccountSettingsRecipeStep : RecipeStepSchemaBase
{
    public override string Name => "MicrosoftAccountSettings";

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildSettingsStep(Name, () =>
            [
                ("AppId", RecipeStepSchemaBuilders.String().Description("Microsoft application (client) ID.")),
                ("AppSecret", RecipeStepSchemaBuilders.String().Description("The Microsoft application (client) secret, protected with the tenant's ASP.NET Core Data Protection keys. A clear value does not work. In recipes, set 'AppSecretSecretName' instead.")),
                ("AppSecretSecretName", RecipeStepSchemaBuilders.SecretName("Microsoft application (client) secret")),
                ("CallbackPath", RecipeStepSchemaBuilders.String().Description("Relative callback path that Microsoft redirects back to after sign-in.")),
                ("SaveTokens", RecipeStepSchemaBuilders.Boolean().Description("Whether to save the access and refresh tokens in the authentication properties. The current value is kept when it is omitted.")),
            ]);
}
