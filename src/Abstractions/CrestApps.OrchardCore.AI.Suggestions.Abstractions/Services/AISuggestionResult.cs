using CrestApps.OrchardCore.AI.Suggestions.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// A suggestion, or why there is none.
/// </summary>
public sealed class AISuggestionResult
{
    /// <summary>
    /// Gets the suggestion.
    /// </summary>
    public AISuggestion Suggestion { get; init; }

    /// <summary>
    /// Gets why there is none.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether there is a suggestion.
    /// </summary>
    public bool Succeeded
        => Error is null && Suggestion is not null;

    /// <summary>
    /// A result without a suggestion.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static AISuggestionResult Fail(string error)
        => new() { Error = error };
}
