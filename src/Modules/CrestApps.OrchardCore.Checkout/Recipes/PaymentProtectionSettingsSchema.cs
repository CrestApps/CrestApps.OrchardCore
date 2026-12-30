using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Checkout.Recipes;

/// <summary>
/// Describes the <c>PaymentProtectionSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PaymentProtectionSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(PaymentProtectionSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("What the store does when card payments are declined across the store far more often than usual.")
            .Properties(
                ("OnDeclineSpike", new JsonSchemaBuilder().AnyOf(new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Notify", "RequireSignIn", "PauseGuestCards"), new JsonSchemaBuilder().Type(SchemaValueType.Integer)).Default("Notify").Description("What happens while the store-wide decline limit is reached. Notify only records a payment issue for the staff, RequireSignIn makes guests sign in to pay by card, and PauseGuestCards offers guests and new customers only other ways to pay.")))
            .AdditionalProperties(true);
}
