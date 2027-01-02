using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Timeline.Models;

namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// A message of a ticket.
/// </summary>
public sealed class TicketAIMessage
{
    /// <summary>Gets or sets who wrote it.</summary>
    public string Author { get; set; }

    /// <summary>Gets or sets whether the customer wrote it.</summary>
    public bool FromCustomer { get; set; }

    /// <summary>Gets or sets whether it is an internal note.</summary>
    public bool Internal { get; set; }

    /// <summary>Gets or sets when it was sent, in UTC.</summary>
    public DateTime SentUtc { get; set; }

    /// <summary>Gets or sets its text.</summary>
    public string Text { get; set; }

    /// <summary>
    /// Reads a reply or a note of a ticket's timeline.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="entry">The entry, which has a text.</param>
    /// <returns>The message.</returns>
    public static TicketAIMessage From(TicketPart ticket, TimelineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(entry);

        return new TicketAIMessage
        {
            Author = entry.AuthorName,
            Internal = entry.Kind == TicketsConstants.EntryKinds.Note || entry.Visibility == TimelineVisibility.Internal,
            FromCustomer = !ticket.Requester.IsEmpty && entry.Author.Kind == ticket.Requester.Kind && entry.Author.Id == ticket.Requester.Id
                || entry.Author.IsEmpty && !string.IsNullOrEmpty(entry.AuthorName) && entry.AuthorName == ticket.RequesterContact?.Name,
            SentUtc = entry.CreatedUtc,
            Text = entry.Body.Trim(),
        };
    }
}
