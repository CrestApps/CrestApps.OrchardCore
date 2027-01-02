namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// The model the suggestions are asked of. The default sends the rendered prompt template as the system message and the
/// input as the user message to the site's utility AI deployment (or its default one, or the deployment the request
/// names); tests and evaluations replace it with a deterministic model.
/// </summary>
public interface IAISuggestionModel
{
    /// <summary>
    /// Gets whether a model can be asked, so a page can say so instead of failing.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when a model is set up.</returns>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the model.
    /// </summary>
    /// <param name="prompt">The system prompt, the input and the template they came from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer, or <see langword="null"/> when no model is set up.</returns>
    Task<AIModelAnswer> CompleteAsync(AIModelPrompt prompt, CancellationToken cancellationToken = default);
}
