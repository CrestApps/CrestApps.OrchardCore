using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Indexes;

/// <summary>
/// Indexes what was billed of agreements.
/// </summary>
public sealed class AgreementBillingIndexProvider : IndexProvider<AgreementBillingRecord>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingIndexProvider"/> class.
    /// </summary>
    public AgreementBillingIndexProvider()
    {
        CollectionName = AgreementsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AgreementBillingRecord> context)
        => context.For<AgreementBillingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new AgreementBillingIndex
            {
                ItemId = record.ItemId,
                AccountId = record.AccountId,
                IsSettled = record.IsSettled,
            });
}
