using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductPricePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProductPricePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProductPricePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The ways a product may be bought.",
            (nameof(ProductPricePart.Prices), ListOf(Record(
                "One way a product may be bought: an amount in a currency, charged once or on a schedule.",
                (nameof(ProductPrice.PriceId), Text("The stable identifier the checkout and the gateway correlate on.")),
                (nameof(ProductPrice.Name), Text("The name shown to the buyer, such as \"Monthly\" or \"Annual\".")),
                (nameof(ProductPrice.Currency), Text("The ISO-4217 currency the amount is expressed in.")),
                (nameof(ProductPrice.Amount), DecimalNumber("The amount, in major currency units.")),
                (nameof(ProductPrice.Kind), Choice<PriceKind>("Whether the amount is charged once or repeats.")),
                (nameof(ProductPrice.BillingDuration), WholeNumber("How many BillingInterval units make one billing cycle.", optional: true)),
                (nameof(ProductPrice.Interval), Choice<BillingInterval>("The unit the billing cycle is measured in.", optional: true)),
                (nameof(ProductPrice.BillingCycleLimit), WholeNumber("How many cycles are billed before the agreement ends on its own. Null bills until the customer cancels.", optional: true)),
                (nameof(ProductPrice.StartDayDelay), WholeNumber("How many days pass before the first cycle is billed.", optional: true)),
                (nameof(ProductPrice.TrialDays), WholeNumber("How many days the buyer has before the first cycle is charged.", optional: true)),
                (nameof(ProductPrice.SetupFee), DecimalNumber("A one-time amount charged alongside the first cycle.", optional: true)),
                (nameof(ProductPrice.SetupFeeDescription), Text("What the setup fee is called on the invoice.")),
                (nameof(ProductPrice.AllowCustomAmount), Flag("Whether the buyer names the amount.")),
                (nameof(ProductPrice.MinimumAmount), DecimalNumber("The least the buyer may name when AllowCustomAmount is set.", optional: true)),
                (nameof(ProductPrice.MaximumAmount), DecimalNumber("The most the buyer may name when AllowCustomAmount is set.", optional: true)),
                (nameof(ProductPrice.AllowQuantity), Flag("Whether the buyer may buy more than one.")),
                (nameof(ProductPrice.MaximumQuantity), WholeNumber("The most the buyer may take when AllowQuantity is set.", optional: true)),
                (nameof(ProductPrice.IsDefault), Flag("Whether this is the price offered when the buyer names none.")),
                (nameof(ProductPrice.IsActive), Flag("Whether the price may be bought at all.")),
                (nameof(ProductPrice.EffectiveFromUtc), UtcDateTime("When the price starts being offered.", optional: true)),
                (nameof(ProductPrice.EffectiveToUtc), UtcDateTime("When the price stops being offered.", optional: true))), "The prices this product is offered at.")));
}
