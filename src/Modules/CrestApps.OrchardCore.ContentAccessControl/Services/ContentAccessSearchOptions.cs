namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// How far the search page reads past hits its searcher may not view, from the
/// <c>OrchardCore:CrestApps:ContentAccessControl:Search</c> configuration section.
/// </summary>
public sealed class ContentAccessSearchOptions
{
    /// <summary>
    /// The configuration section, under <c>OrchardCore</c>.
    /// </summary>
    public const string ConfigurationSection = "CrestApps:ContentAccessControl:Search";

    /// <summary>
    /// The default of <see cref="MaxScannedHits"/>.
    /// </summary>
    public const int DefaultMaxScannedHits = 3000;

    /// <summary>
    /// Gets or sets the most hits one search request reads, from the first hit of the page asked for, to fill a page
    /// whose hits the searcher may not view. Past it, the page is shown with the hits found so far.
    /// </summary>
    public int MaxScannedHits { get; set; } = DefaultMaxScannedHits;
}
