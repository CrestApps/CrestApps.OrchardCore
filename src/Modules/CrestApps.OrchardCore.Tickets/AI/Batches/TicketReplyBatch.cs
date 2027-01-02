namespace CrestApps.OrchardCore.Tickets.AI.Batches;

/// <summary>
/// An exact list of public replies, kept with the token a person is asked about once.
/// </summary>
/// <param name="Lines">The replies.</param>
internal sealed record TicketReplyBatch(IReadOnlyList<TicketReplyLine> Lines)
{
    /// <summary>
    /// The most replies of a list, so that a person can still read what they allow.
    /// </summary>
    public const int MaxLines = 20;

    /// <summary>
    /// What the tokens are for.
    /// </summary>
    public const string Purpose = "ticket-replies";
}
