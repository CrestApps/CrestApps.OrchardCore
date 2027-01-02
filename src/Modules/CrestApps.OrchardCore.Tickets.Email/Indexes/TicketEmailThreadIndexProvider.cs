using CrestApps.OrchardCore.Tickets.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Email.Indexes;

/// <summary>
/// Maps <see cref="TicketEmailThread"/>.
/// </summary>
public sealed class TicketEmailThreadIndexProvider : IndexProvider<TicketEmailThread>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailThreadIndexProvider"/> class.
    /// </summary>
    public TicketEmailThreadIndexProvider()
    {
        CollectionName = TicketsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<TicketEmailThread> context)
        => context.For<TicketEmailThreadIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(thread => new TicketEmailThreadIndex { TicketId = thread.TicketId });
}
