namespace CrestApps.OrchardCore.AI.Suggestions.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a decision on an AI suggestion: never its text or input.
/// </summary>
public sealed class AISuggestionAuditData
{
    /// <summary>Gets or sets the kind of suggestion.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the record the suggestion is about.</summary>
    public string Subject { get; set; }

    /// <summary>Gets or sets the status before the decision.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the decision.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the model that wrote the suggestion.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the user who asked for the suggestion.</summary>
    public string RequestedBy { get; set; }
}
