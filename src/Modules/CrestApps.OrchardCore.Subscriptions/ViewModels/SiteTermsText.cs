using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// One of the texts a person who has or buys a site accepts.
/// </summary>
public sealed class SiteTermsText
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteTermsText"/> class.
    /// </summary>
    /// <param name="name">The name of the document.</param>
    /// <param name="version">The version to show.</param>
    /// <param name="acceptedUtc">When the person accepted it, or <see langword="null"/>.</param>
    public SiteTermsText(string name, WaiverDocumentVersion version, DateTime? acceptedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(version);

        Name = name;
        Version = version;
        AcceptedUtc = acceptedUtc;
    }

    /// <summary>
    /// Gets the name of the document.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the version.
    /// </summary>
    public WaiverDocumentVersion Version { get; }

    /// <summary>
    /// Gets when the person accepted it, in UTC, or <see langword="null"/> when they didn't.
    /// </summary>
    public DateTime? AcceptedUtc { get; }
}
