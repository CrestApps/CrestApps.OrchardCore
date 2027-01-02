namespace CrestApps.OrchardCore.AI.Suggestions.Models;

/// <summary>
/// Where an AI suggestion stands.
/// </summary>
public enum AISuggestionStatus
{
    /// <summary>
    /// Written, waiting for a person.
    /// </summary>
    Pending,

    /// <summary>
    /// A person accepted it, maybe after changing it.
    /// </summary>
    Accepted,

    /// <summary>
    /// A person rejected it.
    /// </summary>
    Rejected,

    /// <summary>
    /// A rule applied it without a person, such as a triage above its desk's confidence threshold.
    /// </summary>
    AutoApplied,

    /// <summary>
    /// A person undid what was applied.
    /// </summary>
    Undone,
}
