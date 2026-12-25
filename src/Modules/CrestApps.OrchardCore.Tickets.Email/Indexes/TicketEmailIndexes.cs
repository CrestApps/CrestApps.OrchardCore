using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Email.Indexes;

/// <summary>
/// Indexes the e-mail address mappings, like the other ticket settings records.
/// </summary>
public sealed class TicketEmailAddressIndex : TicketSettingsRecordIndex;

/// <summary>
/// Indexes a ticket's e-mail thread by ticket.
/// </summary>
public sealed class TicketEmailThreadIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }
}

/// <summary>
/// Indexes the e-mails of tickets' threads by <c>Message-ID</c>.
/// </summary>
public sealed class TicketEmailMessageIndex : MapIndex
{
    /// <summary>
    /// The longest <c>Message-ID</c> kept in the index; a longer one is kept as its hash.
    /// </summary>
    public const int MessageIdLength = 255;

    /// <summary>
    /// Gets or sets the <c>Message-ID</c> as the index keeps it (<see cref="Services.TicketEmailThreads.Key"/>).
    /// </summary>
    public string MessageId { get; set; }

    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }
}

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
