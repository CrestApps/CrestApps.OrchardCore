namespace CrestApps.OrchardCore.Tickets.Core.AI;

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
