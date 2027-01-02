namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// The shared constant values of AI Suggestions.
/// </summary>
public static partial class AISuggestionsConstants
{
    /// <summary>
    /// The YesSql collection the suggestions are stored in.
    /// </summary>
    public const string CollectionName = "AISuggestions";

    /// <summary>
    /// The record kind of a suggestion, for links, workflows and data sets.
    /// </summary>
    public const string RecordKind = "AISuggestion";

    /// <summary>
    /// The purpose AI usage is metered under for every suggestion.
    /// </summary>
    public const string UsagePurpose = "Suggestions";

    /// <summary>
    /// The user id a suggestion asked for by a rule (a workflow on a new ticket) is kept under: the site, not a person.
    /// Only people who see every suggestion see these.
    /// </summary>
    public const string SiteUserId = "Site";

    /// <summary>
    /// The name of the AI Suggestions Agent, which asks for suggestions on records. A module adds the tools of its kinds
    /// to it with <c>AddAISuggestionsAgentTools</c>.
    /// </summary>
    public const string AgentName = "ai-suggestions-agent";

    /// <summary>
    /// The recipe step of suggestions.
    /// </summary>
    public const string RecipeStepName = "AISuggestions";
}
