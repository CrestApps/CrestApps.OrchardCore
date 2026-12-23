using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "StripeSettings" recipe step — imports the Stripe settings. Secrets are taken in clear text and
/// protected on import, are never exported, and keep their stored value when omitted. The account and webhook
/// identifiers describe the source site's connection to Stripe, so the step ignores them.
/// </summary>
public sealed class StripeSettingsRecipeStep : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => "StripeSettings";

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
    {
        var settings = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Stripe settings. A member the step carries replaces the stored one.")
            .Properties(
                ("IsLive", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the live Stripe keys are used. When false, the test keys are used.")),
                ("LivePublishableKey", Key("The live publishable key.", "pk_live_")),
                ("LivePrivateSecret", Secret("The live secret key.", "sk_live_")),
                ("LivePrivateSecretSecretName", SecretName("live Stripe secret key")),
                ("LiveWebhookSecret", Secret("The live webhook signing secret.", "whsec_")),
                ("LiveWebhookSecretSecretName", SecretName("live Stripe webhook signing secret")),
                ("TestPublishableKey", Key("The test publishable key.", "pk_test_")),
                ("TestPrivateSecret", Secret("The test secret key.", "sk_test_")),
                ("TestPrivateSecretSecretName", SecretName("test Stripe secret key")),
                ("TestWebhookSecret", Secret("The test webhook signing secret.", "whsec_")),
                ("TestWebhookSecretSecretName", SecretName("test Stripe webhook signing secret")))
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("Settings", settings),
            ],
            ["Settings"]);
    }

    private static JsonSchemaBuilder Key(string description, string prefix)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description($"{description} It must start with '{prefix}', or the step fails and nothing is stored.");

    private static JsonSchemaBuilder SecretName(string credential)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description($"The name of the secret (OrchardCore.Secrets feature) that holds the {credential}. When it is set, it takes precedence over the protected value. Create the secret with the 'Secrets' recipe step.");

    private static JsonSchemaBuilder Secret(string description, string prefix)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description($"{description} It must start with '{prefix}', or the step fails and nothing is stored. Secret: supply it in clear text and it is data-protected before it is stored. It is never exported, and when it is omitted or empty the destination keeps the value it already stores.");
}
