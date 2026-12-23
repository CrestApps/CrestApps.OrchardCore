using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.AgenticCommerce.Recipes;

/// <summary>
/// Describes <see cref="AgenticCommerceSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class AgenticCommerceSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AgenticCommerceSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How the store sells through AI agents.",
            (nameof(AgenticCommerceSettings.CheckoutLifetimeHours), WholeNumber("How long an agent checkout lasts unless completed, in hours.")),
            (nameof(AgenticCommerceSettings.MaxOpenCheckoutsPerPlatform), WholeNumber("How many open checkouts one agent platform may have at once.")),
            (nameof(AgenticCommerceSettings.AllowUnregisteredUcpPlatforms), Flag("Whether a UCP platform the store doesn't know may buy, when its request is signed with a key from its own profile.")),
            (nameof(AgenticCommerceSettings.AllowEmbeddedCheckout), Flag("Whether a UCP platform may show the store's checkout inside its own page (UCP embedded checkout), when the platform lists the origins that frame it.")),
            (nameof(AgenticCommerceSettings.StripeBusinessProfileId), Text("The store's Stripe business profile ID (profile_…), which agents issue shared payment tokens to.")),
            (nameof(AgenticCommerceSettings.EnableGooglePay), Flag("Whether Google Pay is offered to UCP agents.")),
            (nameof(AgenticCommerceSettings.GooglePayMerchantId), Text("The store's Google Pay merchant ID.")),
            (nameof(AgenticCommerceSettings.GooglePayMerchantName), Text("The name Google Pay shows the buyer; the store's name when empty.")),
            (nameof(AgenticCommerceSettings.GooglePayTestEnvironment), Flag("Whether Google Pay runs in its test environment.")),
            (nameof(AgenticCommerceSettings.EnableDelegatedAuthentication), Flag("Whether an agent that can run 3-D Secure itself is asked to, when the buyer's bank wants to approve a payment, instead of handing the buyer to the store's checkout. It needs the acquirer details below and a payment provider that accepts an outside 3-D Secure result.")),
            (nameof(AgenticCommerceSettings.AcquirerBin), Text("The acquirer's BIN (up to 11 characters), from the payment provider.")),
            (nameof(AgenticCommerceSettings.AcquirerCountry), Text("The acquirer's country, as an ISO 3166-1 alpha-2 code.")),
            (nameof(AgenticCommerceSettings.AcquirerMerchantId), Text("The store's merchant ID at the acquirer (up to 35 characters).")),
            (nameof(AgenticCommerceSettings.AuthenticationMerchantName), Text("The merchant name the buyer's bank shows during 3-D Secure (up to 40 characters).")),
            (nameof(AgenticCommerceSettings.ThreeDSecureRequestorId), Text("The 3-D Secure requestor ID (up to 35 characters), when the store has one.")));
}
