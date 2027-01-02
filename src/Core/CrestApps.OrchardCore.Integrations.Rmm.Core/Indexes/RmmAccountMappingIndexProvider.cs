using CrestApps.OrchardCore.Integrations.Rmm.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Maps account mappings.</summary>
public sealed class RmmAccountMappingIndexProvider : IndexProvider<RmmAccountMapping>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAccountMappingIndexProvider"/> class.</summary>
    public RmmAccountMappingIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmAccountMapping> context)
        => context.For<RmmAccountMappingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(mapping => new RmmAccountMappingIndex
            {
                ItemId = mapping.ItemId,
                ConnectionId = RmmIndexing.Cut(mapping.ConnectionId, RmmIndexing.IdLength),
                ExternalOrganizationId = RmmIndexing.Cut(mapping.ExternalOrganizationId, RmmIndexing.ExternalIdLength),
                AccountId = RmmIndexing.Cut(mapping.AccountId, RmmIndexing.ForeignIdLength),
            });
}
