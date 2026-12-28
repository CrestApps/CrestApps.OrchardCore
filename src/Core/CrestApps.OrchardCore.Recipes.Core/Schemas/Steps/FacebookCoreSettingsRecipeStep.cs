using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Represents the facebook core settings recipe step.
/// </summary>
public sealed class FacebookCoreSettingsRecipeStep : RecipeStepSchemaBase
{
    public override string Name => "FacebookCoreSettings";

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(Name,
            [
                ("AppId", RecipeStepSchemaBuilders.String().Description("Facebook application ID.")),
                ("AppSecret", RecipeStepSchemaBuilders.String().Description("The Facebook application secret, protected with the tenant's ASP.NET Core Data Protection keys. A clear value does not work. In recipes, set 'AppSecretSecretName' instead.")),
                ("AppSecretSecretName", RecipeStepSchemaBuilders.SecretName("Facebook application secret")),
                ("SdkJs", RecipeStepSchemaBuilders.String().Description("Optional URL override for the Facebook JavaScript SDK.")),
                ("FBInit", RecipeStepSchemaBuilders.Boolean().Description("Whether Orchard should emit the FB.init JavaScript bootstrap call.")),
                ("FBInitParams", RecipeStepSchemaBuilders.String().Description("JSON object serialized as the arguments for FB.init.")),
                ("Version", RecipeStepSchemaBuilders.String().Description("Facebook Graph API version to target, for example 'v20.0'. Defaults to 'v3.2'.")),
            ]);
}
