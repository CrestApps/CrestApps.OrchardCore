using System.Security.Claims;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// The record and the user of a suggestion request.
/// </summary>
public sealed class AISuggestionContext
{
    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the user who asks; the kind acts as them.
    /// </summary>
    public ClaimsPrincipal User { get; set; }

    /// <summary>
    /// Gets the extra values, such as the day of time suggestions or a receipt's attachment.
    /// </summary>
    public IDictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
