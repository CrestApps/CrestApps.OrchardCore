using CrestApps.OrchardCore.Integrations.Rmm.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Maps RMM connections.</summary>
public sealed class RmmConnectionIndexProvider : IndexProvider<RmmConnection>
{
    /// <summary>Initializes a new instance of the <see cref="RmmConnectionIndexProvider"/> class.</summary>
    public RmmConnectionIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmConnection> context)
        => context.For<RmmConnectionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(connection => new RmmConnectionIndex
            {
                ItemId = connection.ItemId,
                Name = RmmIndexing.Cut(connection.Name, RmmIndexing.NameLength),
                Provider = RmmIndexing.Cut(connection.Provider, RmmIndexing.ShortLength),
                Enabled = connection.Enabled,
            });
}
