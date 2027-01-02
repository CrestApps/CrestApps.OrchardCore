using CrestApps.OrchardCore.Integrations.Rmm.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Maps RMM alerts.</summary>
public sealed class RmmAlertIndexProvider : IndexProvider<RmmAlert>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAlertIndexProvider"/> class.</summary>
    public RmmAlertIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmAlert> context)
        => context.For<RmmAlertIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(alert => new RmmAlertIndex
            {
                ItemId = alert.ItemId,
                ConnectionId = RmmIndexing.Cut(alert.ConnectionId, RmmIndexing.IdLength),
                AlertKey = RmmIndexing.Cut(alert.AlertKey, RmmIndexing.ExternalIdLength),
                Status = alert.Status.ToString(),
                AccountId = RmmIndexing.Cut(alert.AccountId, RmmIndexing.ForeignIdLength),
                TicketId = RmmIndexing.Cut(alert.TicketId, RmmIndexing.ForeignIdLength),
                Severity = RmmIndexing.Cut(alert.Severity, RmmIndexing.ShortLength),
                RaisedUtc = alert.RaisedUtc,
                ClearedUtc = alert.ClearedUtc,
                Title = RmmIndexing.Cut(alert.Title, RmmIndexing.NameLength),
                DeviceName = RmmIndexing.Cut(alert.DeviceName, RmmIndexing.NameLength),
            });
}
