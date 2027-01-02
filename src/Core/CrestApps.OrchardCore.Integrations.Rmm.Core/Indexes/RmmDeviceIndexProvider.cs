using CrestApps.OrchardCore.Integrations.Rmm.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Maps RMM devices.</summary>
public sealed class RmmDeviceIndexProvider : IndexProvider<RmmDevice>
{
    /// <summary>Initializes a new instance of the <see cref="RmmDeviceIndexProvider"/> class.</summary>
    public RmmDeviceIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmDevice> context)
        => context.For<RmmDeviceIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(device => new RmmDeviceIndex
            {
                ItemId = device.ItemId,
                ConnectionId = RmmIndexing.Cut(device.ConnectionId, RmmIndexing.IdLength),
                ExternalId = RmmIndexing.Cut(device.ExternalId, RmmIndexing.ExternalIdLength),
                AccountId = RmmIndexing.Cut(device.AccountId, RmmIndexing.ForeignIdLength),
                Active = device.Active,
                SyncedUtc = device.SyncedUtc,
            });
}
