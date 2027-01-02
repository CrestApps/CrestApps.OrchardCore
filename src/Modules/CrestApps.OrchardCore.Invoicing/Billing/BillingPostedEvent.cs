using CrestApps.OrchardCore.Invoicing.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Starts when billing review posted items to draft invoices. Input: InvoiceIds, ItemIds, Count.</summary>
public sealed class BillingPostedEvent(IStringLocalizer<BillingPostedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillingPostedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billing Posted"];
}
