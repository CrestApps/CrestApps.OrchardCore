using CrestApps.OrchardCore.AI.Suggestions.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// Gives the model that may read a ticket: the AI assistant of the ticket's desk, with the desk's AI profile. Whatever
/// sends a ticket's text to a model asks here first and uses the model it gets, so a desk without an assistant never has
/// its tickets sent anywhere.
/// </summary>
public interface ITicketAIModelProvider
{
    /// <summary>
    /// Finds the model that may read a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, or <see langword="null"/> when the ticket's desk has no AI assistant.</returns>
    Task<IAISuggestionModel> FindAsync(ContentItem ticket, CancellationToken cancellationToken = default);
}
