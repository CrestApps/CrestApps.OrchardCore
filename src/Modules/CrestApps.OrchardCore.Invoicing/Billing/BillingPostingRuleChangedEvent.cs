using CrestApps.OrchardCore.Invoicing.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Starts when a billing posting rule is created, changed or deleted. Input: RuleId, Name, SourceType, Enabled, Change.</summary>
public sealed class BillingPostingRuleChangedEvent(IStringLocalizer<BillingPostingRuleChangedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillingPostingRuleChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billing Posting Rule Changed"];
}
