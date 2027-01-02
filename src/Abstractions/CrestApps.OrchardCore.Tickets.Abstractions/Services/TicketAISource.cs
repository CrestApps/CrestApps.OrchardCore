using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// A record an AI suggestion for a ticket may read and cite.
/// </summary>
public sealed class TicketAISource
{
    /// <summary>Gets or sets the record, such as a content item or a ticket.</summary>
    public RecordRef Record { get; set; }

    /// <summary>Gets or sets the id the model cites, such as <c>kb-1</c>.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets what it is: <c>Article</c>, <c>SolvedTicket</c> or <c>Note</c>.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the account it belongs to, or <see langword="null"/> for every account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets who may read it.</summary>
    public TicketAISourceVisibility Visibility { get; set; }

    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its text.</summary>
    public string Text { get; set; }
}
