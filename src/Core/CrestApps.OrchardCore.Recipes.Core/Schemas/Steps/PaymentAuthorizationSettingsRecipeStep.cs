using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "PaymentAuthorizationSettings" recipe step: the texts payers sign and the settings of Payment
/// Authorizations.
/// </summary>
public sealed class PaymentAuthorizationSettingsRecipeStep : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => "PaymentAuthorizationSettings";

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
    {
        var template = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The text of one payment rail. A text that differs from the site's becomes a new version.")
            .Properties(
                ("Rail", RecipeStepSchemaBuilders.SuggestedString(["BankDebit", "Card"])
                    .MinLength(1)
                    .Description("The key of the payment rail.")),
                ("Text", OptionalString("The text payers sign, in Liquid. Empty for the built-in draft. Review it with an attorney.")))
            .Required("Rail")
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("RetentionYears", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Integer)
                    .Minimum(1)
                    .Maximum(50)
                    .Description("How many years an authorization and its evidence are kept after it was revoked or ended.")),
                ("CompanyName", OptionalString("The name of the business in the texts. Empty for the site's name.")),
                ("RevocationInstructions", OptionalString("How a payer revokes an authorization, shown in the texts. Empty for the built-in instructions.")),
                ("Templates", RecipeStepSchemaBuilders.Array(template)
                    .Description("The texts by payment rail. A rail that is left out keeps its text.")),
            ],
            []);
    }

    private static JsonSchemaBuilder OptionalString(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description(description);
}
