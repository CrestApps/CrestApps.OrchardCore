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

/// <summary>
/// What a model is asked.
/// </summary>
public sealed class AIModelPrompt
{
    /// <summary>
    /// Gets or sets the prompt template the system prompt was rendered from.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the system prompt.
    /// </summary>
    public string SystemPrompt { get; set; }

    /// <summary>
    /// Gets or sets the input, sent as the user message: the records the user may see, as JSON.
    /// </summary>
    public string Input { get; set; }

    /// <summary>
    /// Gets or sets the AI deployment to ask, or <see langword="null"/> for the site's utility or default deployment.
    /// </summary>
    public string DeploymentName { get; set; }
}

/// <summary>
/// What a model answered.
/// </summary>
/// <param name="Text">The answer.</param>
/// <param name="Model">The model (deployment) that answered.</param>
public sealed record AIModelAnswer(string Text, string Model)
{
    /// <summary>
    /// Gets why there is no answer, in words the person who asked may read, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }
}
