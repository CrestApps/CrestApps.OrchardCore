using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Accounts.B2B.Recipes;

/// <summary>
/// Describes <see cref="B2BAccountPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class B2BAccountPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(B2BAccountPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Lets an account buy from the store as a business: the terms it buys on, the prices it pays, and the most each of its buyers may order. The account's name is its title, its buyers are its members, kept by the Account Members feature, and the places it ships to are its locations, kept by the Account Locations feature.",
            (nameof(B2BAccountPart.Enabled), Flag("Whether the account buys as a business. While it is off, its buyers shop as themselves.")),
            (nameof(B2BAccountPart.TaxId), Text("Its tax or VAT number, printed on its invoices.")),
            (nameof(B2BAccountPart.BillingEmail), Text("Where its invoices are sent, besides to the buyer.")),
            (nameof(B2BAccountPart.OrderLimits), ListOf(Record(
                "The most an order one buyer places may come to before an account admin has to approve it.",
                (nameof(BuyerOrderLimit.UserId), Text("The buyer's user id: one of the account's members.")),
                (nameof(BuyerOrderLimit.Limit), DecimalNumber("The limit, in the store's currency."))), "The most an order each buyer places may come to before an account admin has to approve it, for the buyers that have a limit.")),
            (nameof(B2BAccountPart.Terms), Record(
                "The terms the account buys on.",
                (nameof(AccountTerms.NetDays), WholeNumber("The days the invoice for what's owed is due in, such as 30; none means the account pays at checkout like anyone else.", optional: true)),
                (nameof(AccountTerms.DepositPercent), DecimalNumber("The part of an order, from 0 to 100 percent, paid at checkout before the rest is invoiced.")),
                (nameof(AccountTerms.CreditLimit), DecimalNumber("The most the account may owe at once, in the store's currency, or none for no limit.", optional: true)),
                (nameof(AccountTerms.RequirePurchaseOrder), Flag("Whether its buyers have to give a purchase order number at checkout.")))),
            (nameof(B2BAccountPart.PriceListId), Text("The price list its buyers pay, or none for the store's prices.")),
            (nameof(B2BAccountPart.MonthlyBudget), DecimalNumber("How much its buyers may order in a calendar month, in the store's currency; orders beyond it need an account admin's approval. None is no budget.", optional: true)),
            (nameof(B2BAccountPart.Punchout), Record(
                "How the account's procurement system shops the store by OCI punchout, or none.",
                (nameof(AccountPunchout.Enabled), Flag("Whether the account's procurement system may shop the store by punchout.")),
                (nameof(AccountPunchout.UserId), Text("The user the procurement system shops as: one of the account's buyers.")),
                (nameof(AccountPunchout.KeyHash), Text("The SHA-256 hash of the key, as hex. The key itself is shown once, when it's made.")),
                (nameof(AccountPunchout.KeyCreatedUtc), UtcDateTime("When the punchout key was made, in UTC.", optional: true)))));
}
