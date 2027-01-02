using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Filters a list of suggestions.
/// </summary>
public sealed class AISuggestionQuery
{
    /// <summary>Gets or sets the kind, or <see langword="null"/> for all.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the state, or <see langword="null"/> for all.</summary>
    public AISuggestionStatus? Status { get; set; }

    /// <summary>Gets or sets the record, or an empty reference for all.</summary>
    public RecordRef Subject { get; set; }

    /// <summary>Gets or sets how many to skip.</summary>
    public int Skip { get; set; }

    /// <summary>Gets or sets how many to return, at most 200.</summary>
    public int Take { get; set; } = 20;
}
