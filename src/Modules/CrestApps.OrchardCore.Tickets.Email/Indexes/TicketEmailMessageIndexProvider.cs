using CrestApps.OrchardCore.Tickets.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Email.Indexes;

/// <summary>
/// Maps <see cref="TicketEmailMessage"/>.
/// </summary>
public sealed class TicketEmailMessageIndexProvider : IndexProvider<TicketEmailMessage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailMessageIndexProvider"/> class.
    /// </summary>
    public TicketEmailMessageIndexProvider()
    {
        CollectionName = TicketsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<TicketEmailMessage> context)
        => context.For<TicketEmailMessageIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(message => new TicketEmailMessageIndex
            {
                MessageId = Services.TicketEmailThreads.Key(message.MessageId),
                TicketId = message.TicketId,
            });
}
