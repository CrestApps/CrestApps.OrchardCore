using CrestApps.OrchardCore.AI.Suggestions.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Told when a suggestion is written and when it is decided, after it is saved, such as to start workflows.
/// </summary>
public interface IAISuggestionObserver
{
    /// <summary>
    /// A model wrote a suggestion.
    /// </summary>
    /// <param name="suggestion">The suggestion.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnSuggestedAsync(AISuggestion suggestion, CancellationToken cancellationToken = default);

    /// <summary>
    /// A suggestion was accepted, rejected, applied by a rule or undone.
    /// </summary>
    /// <param name="suggestion">The suggestion, in its new state.</param>
    /// <param name="previous">The state it left.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnDecidedAsync(AISuggestion suggestion, AISuggestionStatus previous, CancellationToken cancellationToken = default);
}
