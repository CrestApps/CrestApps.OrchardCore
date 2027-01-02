using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// One document a buyer accepted.
/// </summary>
public sealed class AcceptedSiteTerms
{
    /// <summary>
    /// Gets or sets the id of the document.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the number of the version that was accepted.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the evidence: when, from where, and the fingerprint of the exact text.
    /// </summary>
    public AssentEvidence Evidence { get; set; }
}
