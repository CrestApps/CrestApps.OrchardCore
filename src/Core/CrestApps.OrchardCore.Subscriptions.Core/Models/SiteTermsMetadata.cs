namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// Kept in the <c>Properties</c> of a waiver document: whether the people who buy a site accept it, and which version the
/// store approved for live sales.
/// </summary>
public sealed class SiteTermsMetadata
{
    /// <summary>
    /// Gets or sets whether the people who buy a site accept the document.
    /// </summary>
    public bool AskBuyers { get; set; }

    /// <summary>
    /// Gets or sets the number of the version approved for live sales, or <see langword="null"/> when none is. A newer
    /// version is not approved until somebody approves it.
    /// </summary>
    public int? ApprovedVersion { get; set; }

    /// <summary>
    /// Gets or sets when that version was approved, in UTC.
    /// </summary>
    public DateTime? ApprovedUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who approved it.
    /// </summary>
    public string ApprovedByUserId { get; set; }
}
