using CrestApps.OrchardCore.Tickets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Core.Indexes;

/// <summary>
/// Maps a recurring ticket schedule to its index row, in the service desk's collection.
/// </summary>
public sealed class RecurringTicketScheduleIndexProvider : IndexProvider<RecurringTicketSchedule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecurringTicketScheduleIndexProvider"/> class.
    /// </summary>
    public RecurringTicketScheduleIndexProvider()
    {
        CollectionName = TicketsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RecurringTicketSchedule> context)
        => context.For<RecurringTicketScheduleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(schedule => new RecurringTicketScheduleIndex
            {
                ItemId = schedule.ItemId,
                Name = schedule.Name?.Length > NameLengthOf ? schedule.Name[..NameLengthOf] : schedule.Name,
                Enabled = schedule.Enabled,
                NextRunUtc = schedule.Enabled ? schedule.NextRunUtc : null,
            });

    private const int NameLengthOf = TicketSettingsRecordIndex.NameLength;
}
