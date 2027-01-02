using CrestApps.OrchardCore.AccountingSync.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Maps <see cref="AccountingSyncEntry"/> to <see cref="AccountingSyncEntryIndex"/>.
/// </summary>
public sealed class AccountingSyncEntryIndexProvider : IndexProvider<AccountingSyncEntry>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingSyncEntryIndexProvider"/> class.
    /// </summary>
    public AccountingSyncEntryIndexProvider()
    {
        CollectionName = AccountingSyncConstants.LogCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AccountingSyncEntry> context)
        => context.For<AccountingSyncEntryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new AccountingSyncEntryIndex
            {
                ItemId = entry.ItemId,
                Key = AccountingSyncIndexSchema.Trim(entry.Key, 255),
                ProviderName = AccountingSyncIndexSchema.Trim(entry.ProviderName, 50),
                Kind = AccountingSyncIndexSchema.Trim(entry.Kind, 50),
                LocalId = AccountingSyncIndexSchema.Trim(entry.LocalId, 255),
                ExternalId = AccountingSyncIndexSchema.Trim(entry.ExternalId, 255),
                Status = entry.Status,
                CreatedUtc = entry.CreatedUtc,
            });
}
