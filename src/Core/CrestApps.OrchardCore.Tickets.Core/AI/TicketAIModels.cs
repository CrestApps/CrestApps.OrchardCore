using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Timeline.Models;

namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// Who an AI suggestion for a ticket is written for: whether they read internal notes and which accounts they see.
/// </summary>
public sealed class TicketAIViewer
{
    /// <summary>Gets or sets the user's id.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets whether the user reads internal notes and internal sources (an agent).</summary>
    public bool SeesInternal { get; set; }

    /// <summary>
    /// Gets or sets the accounts the user sees, or <see langword="null"/> when the ticket permissions alone decide (an
    /// agent: the tickets offered were already checked one by one).
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; set; }

    /// <summary>
    /// Returns whether the user sees an account's records.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public bool SeesAccount(string accountId)
        => AccountIds is null || (!string.IsNullOrEmpty(accountId) && AccountIds.Contains(accountId, StringComparer.Ordinal));
}

/// <summary>
/// A ticket as an AI suggestion reads it.
/// </summary>
public sealed class TicketAITicket
{
    /// <summary>Gets or sets the ticket's id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets its subject.</summary>
    public string Subject { get; set; }

    /// <summary>Gets or sets the channel it came in on.</summary>
    public string Channel { get; set; }

    /// <summary>Gets or sets its status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets its messages, oldest first.</summary>
    public List<TicketAIMessage> Thread { get; set; } = [];
}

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

/// <summary>
/// A label a triage may choose: a category, a priority or a desk.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
public sealed record TicketAIOption(string Id, string Name);

/// <summary>
/// The labels a triage may choose from, with the guides that say when each applies.
/// </summary>
public sealed class TicketTriageOptions
{
    /// <summary>Gets or sets the categories.</summary>
    public List<TicketAIOption> Categories { get; set; } = [];

    /// <summary>Gets or sets the priorities, least urgent first.</summary>
    public List<TicketAIOption> Priorities { get; set; } = [];

    /// <summary>Gets or sets the desks the user may file tickets in.</summary>
    public List<TicketAIOption> Desks { get; set; } = [];

    /// <summary>Gets or sets when each priority applies.</summary>
    public string PriorityGuide { get; set; }

    /// <summary>Gets or sets which desk takes what.</summary>
    public string DeskGuide { get; set; }
}
