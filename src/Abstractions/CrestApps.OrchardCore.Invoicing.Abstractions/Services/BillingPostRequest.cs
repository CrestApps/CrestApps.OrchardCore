using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What to post.
/// </summary>
public sealed class BillingPostRequest
{
    /// <summary>
    /// Gets or sets the cut-off day: approved items dated on or before it are posted, later ones wait.
    /// </summary>
    public DateOnly CutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the items to post, or empty to post every approved item up to the cut-off day.
    /// </summary>
    public IReadOnlyCollection<string> ItemIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the only customer to post, or an empty reference for every customer.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the only source type to post, or <see langword="null"/> for every source.
    /// </summary>
    public string SourceType { get; set; }

    /// <summary>
    /// Gets or sets who posts, or <see langword="null"/> for a rule.
    /// </summary>
    public BillingReviewer Reviewer { get; set; }
}
