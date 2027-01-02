namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// What applying a suggestion did.
/// </summary>
public sealed class AISuggestionApplyResult
{
    /// <summary>
    /// Gets why it was not applied, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets the route values of the page to open next (the draft that was made), or <see langword="null"/>.
    /// </summary>
    public IDictionary<string, object> Route { get; init; }

    /// <summary>
    /// Gets what was applied, kept on the suggestion (ids of the drafts, values replaced), or <see langword="null"/>.
    /// </summary>
    public System.Text.Json.Nodes.JsonObject Result { get; init; }

    /// <summary>
    /// Gets what could not be applied when the rest was, for the person who accepted, or <see langword="null"/>.
    /// </summary>
    public string Warning { get; init; }

    /// <summary>
    /// Gets whether it was applied.
    /// </summary>
    public bool Succeeded
        => Error is null;

    /// <summary>
    /// A result for a suggestion that was not applied.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static AISuggestionApplyResult Fail(string error)
        => new() { Error = error };
}
