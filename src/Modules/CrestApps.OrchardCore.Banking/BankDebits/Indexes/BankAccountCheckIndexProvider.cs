using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.BankDebits.Indexes;

/// <summary>
/// Fills the index of account checks. The amounts are never in it.
/// </summary>
internal sealed class BankAccountCheckIndexProvider : IndexProvider<BankAccountCheck>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankAccountCheckIndexProvider"/> class.
    /// </summary>
    public BankAccountCheckIndexProvider()
    {
        CollectionName = BankDebitsConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<BankAccountCheck> context)
    {
        context
            .For<BankAccountCheckIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(check => new BankAccountCheckIndex
            {
                ItemId = check.ItemId,
                BankAccountId = check.BankAccountId,
                AccountKey = check.AccountKey,
                CreatedUtc = check.CreatedUtc,
            });
    }
}
