using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// What a change move did: the change's ticket, or why it was refused.
/// </summary>
public sealed class ChangeResult
{
    /// <summary>
    /// Gets the change's ticket.
    /// </summary>
    public ContentItem Ticket { get; init; }

    /// <summary>
    /// Gets why the move was refused.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets whether the move was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
