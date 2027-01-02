using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// How an address gives the codes of a state's local taxes: the code of the home, the code of the work, the code of
/// someone who lives in another state, and the state's own list of places.
/// </summary>
public sealed class LocalTaxCodeRule : CatalogItem
{
    /// <summary>
    /// Gets or sets the state, such as US-OH.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets how the home gives its code.
    /// </summary>
    public LocalTaxCodeSource Home { get; set; }

    /// <summary>
    /// Gets or sets how the work gives its code.
    /// </summary>
    public LocalTaxCodeSource Work { get; set; }

    /// <summary>
    /// Gets or sets how the work gives the home's code of someone who lives in another state.
    /// </summary>
    public LocalTaxCodeSource Nonresident { get; set; }

    /// <summary>
    /// Gets or sets the home's code of someone who lives in another state, such as NONRESIDENT.
    /// </summary>
    public string NonresidentCode { get; set; }

    /// <summary>
    /// Gets or sets the code of work outside any municipality.
    /// </summary>
    public string NoMunicipalityCode { get; set; }

    /// <summary>
    /// Gets or sets whether a home whose place has no code has no tax, as most of the places have none.
    /// </summary>
    public bool UnlistedHomeHasNoTax { get; set; }

    /// <summary>
    /// Gets or sets whether the home of January 1 counts for the whole year.
    /// </summary>
    public bool HomeOfJanuary1 { get; set; }

    /// <summary>
    /// Gets or sets the FIPS codes of the counties whose own tax replaces the ones that go by a code.
    /// </summary>
    public IList<string> CountiesWithoutCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the cities that levy their tax in the whole of a county: the county's FIPS code with the city's
    /// jurisdiction.
    /// </summary>
    public IDictionary<string, string> CityOfCounty { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the state's list, a place each: code|county|municipality|school district.
    /// </summary>
    public IList<string> Places { get; set; } = [];

    /// <summary>
    /// Gets or sets the first day of the rule, or <see langword="null"/> when it has none.
    /// </summary>
    public DateOnly? FirstDay { get; set; }

    /// <summary>
    /// Gets or sets the last day of the rule, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LastDay { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the rule comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the rule is in effect on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly day)
        => (FirstDay is null || FirstDay <= day) && (LastDay is null || LastDay >= day);
}
