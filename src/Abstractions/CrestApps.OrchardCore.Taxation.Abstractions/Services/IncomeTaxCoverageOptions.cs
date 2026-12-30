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

/// <summary>
/// A tax a country pack ships rules for, and whom it applies to, as on <see cref="IncomeTaxRule"/>.
/// </summary>
public sealed class IncomeTaxCoverage
{
    /// <summary>Gets or sets the jurisdiction, such as US or US-MI.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the tax's code, such as US-FIT.</summary>
    public string TaxCode { get; set; }

    /// <summary>Gets or sets the jurisdiction whose registration covers the tax when it isn't its own, or <see langword="null"/>.</summary>
    public string CollectedBy { get; set; }

    /// <summary>Gets or sets the tax category whose income is taxed.</summary>
    public string Category { get; set; } = IncomeTaxCategories.IncomeTax;

    /// <summary>Gets or sets whether the tax goes by where the person works, never where they live.</summary>
    public bool ByPlaceOfWork { get; set; }

    /// <summary>Gets or sets the jurisdictions whose people the tax doesn't apply to.</summary>
    public IReadOnlyList<string> ExceptJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the tax applies only to some people of the jurisdiction (a program with exemptions, a tax of
    /// some employers), so a missing rule is a warning and never stops a payment.
    /// </summary>
    public bool Optional { get; set; }

    /// <summary>
    /// Gets the coverage as a rule with no amounts, so one filter decides whom a rule and a covered tax apply to.
    /// </summary>
    /// <returns>The rule.</returns>
    public IncomeTaxRule ToRule()
        => new()
        {
            Name = TaxCode,
            TaxCode = TaxCode,
            Jurisdiction = Jurisdiction,
            CollectedBy = CollectedBy,
            Category = Category,
            ByPlaceOfWork = ByPlaceOfWork,
            ExceptJurisdictions = [.. ExceptJurisdictions ?? []],
        };
}
