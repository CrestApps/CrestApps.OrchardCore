namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Whose suggestions a person may see: their own, or everyone's with
/// <see cref="AISuggestionsPermissions.ViewAllAISuggestions"/>.
/// </summary>
/// <param name="All">Whether every suggestion is visible.</param>
/// <param name="UserId">The person whose suggestions are visible otherwise.</param>
public sealed record AISuggestionScope(bool All, string UserId)
{
    /// <summary>
    /// Gets whether nothing is visible.
    /// </summary>
    public bool IsEmpty
        => !All && string.IsNullOrEmpty(UserId);
}
