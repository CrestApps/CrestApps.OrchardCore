namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// Kept on a checkout: the terms its buyer accepted, until the purchase gives them an account to record it for.
/// </summary>
public sealed class SiteTermsAcceptance
{
    /// <summary>
    /// Gets or sets the accepted documents.
    /// </summary>
    public IList<AcceptedSiteTerms> Documents { get; set; } = [];

    /// <summary>
    /// Returns whether a version of a document was accepted.
    /// </summary>
    /// <param name="documentId">The id of the document.</param>
    /// <param name="versionNumber">The number of the version.</param>
    public bool Has(string documentId, int versionNumber)
        => Documents?.Any(document => document.VersionNumber == versionNumber && string.Equals(document.DocumentId, documentId, StringComparison.Ordinal)) == true;
}
