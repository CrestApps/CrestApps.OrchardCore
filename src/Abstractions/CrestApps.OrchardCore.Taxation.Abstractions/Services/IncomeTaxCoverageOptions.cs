namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// The countries whose pack is on. The site has a list of the taxes to expect in each
/// (<see cref="IIncomeTaxCoverageManager"/>): an empty one means the list is lost, never that there are no taxes, so a payer
/// registered there can't be paid from.
/// </summary>
public sealed class IncomeTaxCoverageOptions
{
    /// <summary>
    /// Gets the countries, such as US.
    /// </summary>
    public HashSet<string> Countries { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether a jurisdiction is in a country whose pack is on.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction, such as US or US-MI.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Covers(string jurisdiction)
        => !string.IsNullOrEmpty(jurisdiction) && Countries.Contains(jurisdiction.Split('-')[0]);
}
