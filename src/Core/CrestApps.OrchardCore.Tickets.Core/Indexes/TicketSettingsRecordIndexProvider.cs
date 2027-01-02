using CrestApps.Core.Models;
using CrestApps.OrchardCore.Tickets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Core.Indexes;

/// <summary>
/// Maps a kind of settings record to its index, in the service desk's collection.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
/// <typeparam name="TIndex">Its index.</typeparam>
public sealed class TicketSettingsRecordIndexProvider<T, TIndex> : IndexProvider<T>
    where T : CatalogItem, ITicketSettingsRecord
    where TIndex : TicketSettingsRecordIndex, new()
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketSettingsRecordIndexProvider{T, TIndex}"/> class.
    /// </summary>
    public TicketSettingsRecordIndexProvider()
    {
        CollectionName = TicketsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<T> context)
        => context.For<TIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new TIndex
            {
                ItemId = record.ItemId,
                Name = record.Name?.Length > TicketSettingsRecordIndex.NameLength ? record.Name[..TicketSettingsRecordIndex.NameLength] : record.Name,
            });
}
