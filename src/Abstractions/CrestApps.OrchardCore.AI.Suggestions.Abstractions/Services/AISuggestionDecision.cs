using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// A decision on a suggestion.
/// </summary>
public sealed class AISuggestionDecision
{
    /// <summary>
    /// Gets or sets the new state: <see cref="AISuggestionStatus.Accepted"/>, <see cref="AISuggestionStatus.Rejected"/>,
    /// <see cref="AISuggestionStatus.AutoApplied"/> or <see cref="AISuggestionStatus.Undone"/>.
    /// </summary>
    public AISuggestionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who decided; <see langword="null"/> for a rule.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets a note, such as why it was rejected.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets what was kept, when the person changed the suggestion before accepting it, or what a rule changed
    /// (the values it replaced, for undoing it); <see langword="null"/> keeps the result.
    /// </summary>
    public JsonObject Result { get; set; }
}
