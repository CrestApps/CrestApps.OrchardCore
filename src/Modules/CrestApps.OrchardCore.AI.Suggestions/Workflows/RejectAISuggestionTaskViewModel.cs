namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// The settings of <see cref="RejectAISuggestionTask"/>.
/// </summary>
public class RejectAISuggestionTaskViewModel
{
    /// <summary>Gets or sets the suggestion's id.</summary>
    public string Suggestion { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }
}
