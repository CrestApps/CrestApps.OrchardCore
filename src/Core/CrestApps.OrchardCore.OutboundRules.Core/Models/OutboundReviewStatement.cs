namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What a named administrator states: that a lawyer reviewed the rules of these places.
/// </summary>
public sealed class OutboundReviewStatement
{
    /// <summary>
    /// Gets or sets the codes of the places, such as <c>US-FL</c>.
    /// </summary>
    public string[] Places { get; set; } = [];

    /// <summary>
    /// Gets or sets the lawyer.
    /// </summary>
    public string Reviewer { get; set; }

    /// <summary>
    /// Gets or sets where the review is kept, such as a file number.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the last day the review counts.
    /// </summary>
    public DateOnly ReviewDue { get; set; }
}
