using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// A tax a site is expected to have a rule for, and whom it applies to, as on <see cref="IncomeTaxRule"/>. It is what turns
/// "no rule at all" into a problem: a payer registered where the tax is owed must not pay people as if it didn't exist. The
/// taxes ship as recipes and are edited on the site, like the income tax rules.
/// </summary>
public sealed class IncomeTaxCoverage : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>Gets or sets the jurisdiction, such as US or US-MI.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the tax's code, such as US-FIT. A code is in the list once.</summary>
    public string TaxCode { get; set; }

    /// <summary>Gets or sets the jurisdiction whose registration covers the tax when it isn't its own, or <see langword="null"/>.</summary>
    public string CollectedBy { get; set; }

    /// <summary>Gets or sets the tax category whose income is taxed.</summary>
    public string Category { get; set; } = IncomeTaxCategories.IncomeTax;

    /// <summary>Gets or sets whether the tax goes by where the person works, never where they live.</summary>
    public bool ByPlaceOfWork { get; set; }

    /// <summary>Gets or sets the jurisdictions whose people the tax doesn't apply to.</summary>
    public List<string> ExceptJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the tax applies only to some people of the jurisdiction (a program with exemptions, a tax of
    /// some employers), so a missing rule is a warning and never stops a payment.
    /// </summary>
    public bool Optional { get; set; }

    /// <summary>
    /// Gets or sets whether cities, counties or districts of the jurisdiction tax pay without being in the list, such as
    /// those of US-KY: a place that a person lives or works in, with no rule and no tax in the list, is said on the pay.
    /// </summary>
    public bool HasUnlistedPlaces { get; set; }

    /// <summary>
    /// Gets or sets the first pay date the tax is owed on, or <see langword="null"/> when it always has been.
    /// </summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last pay date the tax is owed on, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the tax is expected on a pay date.
    /// </summary>
    /// <param name="payDate">The pay date.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly payDate)
        => (EffectiveFrom is null || EffectiveFrom <= payDate) && (EffectiveTo is null || EffectiveTo >= payDate);

    /// <summary>
    /// Gets whether the tax is a jurisdiction's own, or is collected with its registration.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsOf(string jurisdiction)
        => !string.IsNullOrEmpty(jurisdiction)
            && (string.Equals(Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
                || string.Equals(CollectedBy, jurisdiction, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets the tax as a rule with no amounts, so one filter decides whom a rule and an expected tax apply to.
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
