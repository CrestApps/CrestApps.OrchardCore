namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// A ticket on an account's Tickets tab.
/// </summary>
public sealed class AccountTicketRow
{
    public string Id { get; set; }

    public string Number { get; set; }

    public string Subject { get; set; }

    public string Status { get; set; }

    public string StatusColor { get; set; }

    public string Priority { get; set; }

    public DateTime? ModifiedUtc { get; set; }
}
