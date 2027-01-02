using CrestApps.OrchardCore.Invoicing.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Invoicing.Core.Indexes;

/// <summary>
/// Maps <see cref="BillingPostingRule"/> to <see cref="BillingPostingRuleIndex"/>.
/// </summary>
public sealed class BillingPostingRuleIndexProvider : IndexProvider<BillingPostingRule>
{
    public BillingPostingRuleIndexProvider()
    {
        CollectionName = InvoicingConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<BillingPostingRule> context)
        => context
            .For<BillingPostingRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(rule => new BillingPostingRuleIndex
            {
                ItemId = rule.ItemId,
                Name = rule.Name is { Length: > InvoiceIndexProvider.TextLength } name ? name[..InvoiceIndexProvider.TextLength] : rule.Name,
                SourceType = rule.SourceType is { Length: > BillableItemReviewIndexProvider.KindLength } source ? source[..BillableItemReviewIndexProvider.KindLength] : rule.SourceType,
                Enabled = rule.Enabled,
            });
}
