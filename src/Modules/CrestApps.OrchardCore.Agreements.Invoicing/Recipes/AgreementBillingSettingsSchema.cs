using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Recipes;

/// <summary>
/// Describes <see cref="AgreementBillingSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class AgreementBillingSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementBillingSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("How agreements are billed.")
            .Properties(
                (nameof(AgreementBillingSettings.DefaultCollectionMode), new JsonSchemaBuilder().AnyOf(new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Manual", "AutoPay"), new JsonSchemaBuilder().Type(SchemaValueType.Integer)).Description("How an agreement that doesn't say is collected when its billing starts: Manual (0) issues its invoices, AutoPay (1) also charges the account's default payment method.")),
                (nameof(AgreementBillingSettings.PaymentTermId), new JsonSchemaBuilder().Type(SchemaValueType.String, SchemaValueType.Null).Description("The payment term of agreement invoices. Empty means the one of Invoicing.")),
                (nameof(AgreementBillingSettings.SendInvoices), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(false).Description("Whether the invoices of agreements collected by hand are sent to the account when they are issued.")),
                (nameof(AgreementBillingSettings.CreditUnusedDays), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(true).Description("Whether days that were billed and no longer run, such as after a cancellation, are put on a draft credit note.")))
            .AdditionalProperties(true);
}
