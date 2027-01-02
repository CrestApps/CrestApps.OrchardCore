using CrestApps.OrchardCore.AI.Suggestions.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Asks an AI model for a suggestion about one record and keeps it until a person decides. The caller builds the input
/// from what the user may see (it acts as the user and checks their permissions first); the service renders the prompt
/// template, asks the model, cleans the answer with <see cref="AISuggestionGuards"/>, lets the caller read it and keeps
/// it as a <see cref="AISuggestionStatus.Pending"/> suggestion.
/// </summary>
public interface IAISuggestionService
{
    /// <summary>
    /// Gets whether a model is set up.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when suggestions can be asked for.</returns>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the model and keeps what it suggested.
    /// </summary>
    /// <param name="request">What to ask, for whom and about which record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why there is none.</returns>
    Task<AISuggestionResult> SuggestAsync(AISuggestionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a suggestion.
    /// </summary>
    /// <param name="suggestionId">The suggestion's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or <see langword="null"/>.</returns>
    Task<AISuggestion> FindAsync(string suggestionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a decision: a pending suggestion is accepted, rejected or applied by a rule; an applied or accepted one
    /// is undone. The caller checks that the user may decide it.
    /// </summary>
    /// <param name="suggestionId">The suggestion's id.</param>
    /// <param name="decision">The decision.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why it was not changed.</returns>
    Task<AISuggestionResult> DecideAsync(string suggestionId, AISuggestionDecision decision, CancellationToken cancellationToken = default);
}
