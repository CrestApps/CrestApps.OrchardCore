using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// The taxes the country packs that are on ship rules for. It is what turns "no rule at all" into a problem: a payer
/// registered where a pack covers a tax, with no rule for it, must not pay people as if the tax didn't exist.
/// </summary>
public sealed class IncomeTaxCoverageOptions
{
    /// <summary>
    /// Gets the taxes covered.
    /// </summary>
    public List<IncomeTaxCoverage> Taxes { get; } = [];

    /// <summary>
    /// Gets the states whose cities, counties or districts tax pay without a full list of them here, such as US-OH: a place
    /// of one that a person lives or works in, with no rule and no covered tax, is said on the pay.
    /// </summary>
    public HashSet<string> StatesWithUnlistedPlaces { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether any tax of a jurisdiction, or one collected with its registration, is covered.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction, such as US or US-MI.</param>
    /// <returns><see langword="true"/> when a tax is covered.</returns>
    public bool Covers(string jurisdiction)
        => !string.IsNullOrEmpty(jurisdiction)
            && Taxes.Any(tax => string.Equals(tax.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
                || string.Equals(tax.CollectedBy, jurisdiction, StringComparison.OrdinalIgnoreCase));
}
