using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;

/// <summary>
/// Indexes a suggestion by kind, record, user, state and days.
/// </summary>
public sealed class AISuggestionIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the kind.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the kind of the record it is about.</summary>
    public string SubjectKind { get; set; }

    /// <summary>Gets or sets the id of the record it is about.</summary>
    public string SubjectId { get; set; }

    /// <summary>Gets or sets the user the model acted for.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets the state.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the confidence, from 0 to 1.</summary>
    public decimal? Confidence { get; set; }

    /// <summary>Gets or sets when it was written, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>Gets or sets when it was decided, in UTC.</summary>
    public DateTime? DecidedUtc { get; set; }
}
