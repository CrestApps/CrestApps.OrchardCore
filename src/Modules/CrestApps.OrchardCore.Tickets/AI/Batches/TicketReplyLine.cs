namespace CrestApps.OrchardCore.Tickets.AI.Batches;

/// <summary>
/// A reply of a prepared list, as it was shown.
/// </summary>
/// <param name="TicketId">The id of the ticket.</param>
/// <param name="Number">The number of the ticket.</param>
/// <param name="Title">The title of the ticket.</param>
/// <param name="Requester">Who gets the reply, or <see langword="null"/> when they have no name.</param>
/// <param name="Body">The text.</param>
/// <param name="StatusId">The status the ticket moves to with the reply, or <see langword="null"/>.</param>
/// <param name="Fingerprint">What the reply was written for: it changes when somebody writes on the ticket or moves it.</param>
internal sealed record TicketReplyLine(
    string TicketId,
    string Number,
    string Title,
    string Requester,
    string Body,
    string StatusId,
    string Fingerprint);
