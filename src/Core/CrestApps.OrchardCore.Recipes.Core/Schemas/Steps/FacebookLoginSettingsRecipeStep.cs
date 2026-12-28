using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Represents the facebook login settings recipe step.
/// </summary>
public sealed class FacebookLoginSettingsRecipeStep : RecipeStepSchemaBase
{
    public override string Name => "FacebookLoginSettings";

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(Name,
            [
                ("CallbackPath", RecipeStepSchemaBuilders.String().Description("Relative callback path that Facebook redirects back to after sign-in.")),
                ("SaveTokens", RecipeStepSchemaBuilders.Boolean().Description("Whether to save the access and refresh tokens in the authentication properties. The current value is kept when it is omitted.")),
            ]);
}
