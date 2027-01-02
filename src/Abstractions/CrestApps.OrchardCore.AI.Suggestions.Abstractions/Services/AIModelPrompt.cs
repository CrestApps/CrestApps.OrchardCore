namespace CrestApps.OrchardCore.AI.Suggestions.Services;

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
