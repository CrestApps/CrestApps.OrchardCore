using CrestApps.OrchardCore.AccountingSync.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Maps <see cref="AccountingMapping"/> to <see cref="AccountingMappingIndex"/>.
/// </summary>
public sealed class AccountingMappingIndexProvider : IndexProvider<AccountingMapping>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingMappingIndexProvider"/> class.
    /// </summary>
    public AccountingMappingIndexProvider()
    {
        CollectionName = AccountingSyncConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AccountingMapping> context)
        => context.For<AccountingMappingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(mapping => new AccountingMappingIndex
            {
                ItemId = mapping.ItemId,
                ProviderName = AccountingSyncIndexSchema.Trim(mapping.ProviderName, 50),
                Kind = AccountingSyncIndexSchema.Trim(mapping.Kind, 50),
                LocalId = AccountingSyncIndexSchema.Trim(mapping.LocalId, 255),
                ExternalId = AccountingSyncIndexSchema.Trim(mapping.ExternalId, 255),
            });
}
