using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// What the kind read from an answer.
/// </summary>
public sealed class AISuggestionReading
{
    /// <summary>
    /// Gets or sets the suggestion as the kind reads it.
    /// </summary>
    public JsonObject Result { get; set; }

    /// <summary>
    /// Gets or sets the text to keep and show, or <see langword="null"/> for the answer as it was cleaned.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets how sure the model said it was, from 0 to 1.
    /// </summary>
    public decimal? Confidence { get; set; }

    /// <summary>
    /// Gets or sets why the answer couldn't be read, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }
}
