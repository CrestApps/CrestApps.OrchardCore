namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What opening a ticket from a template did: the ticket and its children, or why it was refused.
/// </summary>
public sealed class TicketTemplateResult
{
    /// <summary>
    /// Gets the ticket opened.
    /// </summary>
    public global::OrchardCore.ContentManagement.ContentItem Ticket { get; init; }

    /// <summary>
    /// Gets the child tickets opened with it.
    /// </summary>
    public IReadOnlyList<global::OrchardCore.ContentManagement.ContentItem> Children { get; init; } = [];

    /// <summary>
    /// Gets why the ticket was refused.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets what went wrong after the ticket was opened, such as a child ticket a desk refused.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// Gets whether the ticket was opened.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
