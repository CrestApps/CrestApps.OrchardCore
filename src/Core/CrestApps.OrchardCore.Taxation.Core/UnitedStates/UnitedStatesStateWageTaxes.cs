using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The taxes the states collect on wages besides income tax: unemployment insurance and the charges collected with it,
/// disability insurance, paid leave, training, transit and workers' compensation. A site registered in a state is expected
/// to have a rule for each, whether or not a recipe has its figures for the year.
/// </summary>
public static class UnitedStatesStateWageTaxes
{
    // Every state, the district, Puerto Rico and the Virgin Islands insure their own workers.
    private static readonly string[] _unemployment =
    [
        "AK", "AL", "AR", "AZ", "CA", "CO", "CT", "DC", "DE", "FL", "GA", "HI", "IA", "ID", "IL", "IN", "KS", "KY", "LA", "MA", "MD",
        "ME", "MI", "MN", "MO", "MS", "MT", "NC", "ND", "NE", "NH", "NJ", "NM", "NV", "NY", "OH", "OK", "OR", "PA", "PR", "RI", "SC",
        "SD", "TN", "TX", "UT", "VA", "VI", "VT", "WA", "WI", "WV", "WY",
    ];

    // The other taxes everyone covered in the state owes, by the category of the wages they are on.
    private static readonly Dictionary<string, string[]> _programs = new(StringComparer.Ordinal)
    {
        [IncomeTaxCategories.Unemployment] =
        [
            "US-AK-SUI-EE", "US-AR-ADMIN", "US-CA-ETT", "US-CA-SDI", "US-DC-ADMIN", "US-DC-UPL", "US-HI-ET", "US-MA-COVID", "US-MA-WTF", "US-ME-CSSF", "US-ME-UPAF", "US-MN-ADDL",
            "US-MT-AFT", "US-NJ-SUI-EE", "US-NJ-WF", "US-NJ-WF-EE", "US-NM-WCFEE-EE", "US-NM-WCFEE-ER", "US-NY-RSF", "US-OH-TCSF", "US-OR-WBF-EE", "US-OR-WBF-ER",
            "US-PA-SUI-EE", "US-PR-ESPECIAL", "US-SD-ADMFEE", "US-SD-INVFEE", "US-WA-WC-EE", "US-WA-WC-ER",
        ],
        [IncomeTaxCategories.SocialInsurance] =
        [
            "US-CO-FAMLI-EE", "US-CO-FAMLI-ER", "US-CT-PFML", "US-HI-TDI", "US-MA-PFML-EE", "US-MA-PFML-ER", "US-ME-PFML-EE", "US-ME-PFML-ER",
            "US-MN-PFML-EE", "US-MN-PFML-ER", "US-NJ-FLI", "US-NJ-TDI-EE", "US-NJ-TDI-ER", "US-NY-DBL", "US-NY-PFL", "US-OR-PFML-EE",
            "US-OR-PFML-ER", "US-PR-SINOT-EE", "US-PR-SINOT-ER", "US-RI-TDI", "US-WA-LTC", "US-WA-PFML-EE", "US-WA-PFML-ER",
        ],
        [IncomeTaxCategories.IncomeTax] = ["US-OR-STT", "US-VT-CCC-EE", "US-VT-CCC-ER"],
    };

    // Taxes only some employers owe, that start or change on their own, or that may already be in the rate of the notice:
    // without a rule the pay run says so and goes on.
    private static readonly (string TaxCode, string Category)[] _optional =
    [
        ("US-DE-OPTECH", IncomeTaxCategories.Unemployment),
        ("US-DE-PFMLM-EE", IncomeTaxCategories.SocialInsurance),
        ("US-DE-PFMLM-ER", IncomeTaxCategories.SocialInsurance),
        ("US-DE-PFMLP-EE", IncomeTaxCategories.SocialInsurance),
        ("US-DE-PFMLP-ER", IncomeTaxCategories.SocialInsurance),
        ("US-MA-EMAC", IncomeTaxCategories.Unemployment),
        ("US-MD-FAMLI-EE", IncomeTaxCategories.SocialInsurance),
        ("US-MD-FAMLI-ER", IncomeTaxCategories.SocialInsurance),
        ("US-RI-JDF", IncomeTaxCategories.Unemployment),
        ("US-VT-HCC", IncomeTaxCategories.Unemployment),
    ];

    // Taxes of a district within a state, by where the person works.
    private static readonly (string TaxCode, string Jurisdiction, string CollectedBy)[] _districts =
    [
        ("US-NY-MCTMT-1", "US-NY-NYC", "US-NY"),
        ("US-NY-MCTMT-2", "US-NY-MCTD2", "US-NY"),
        ("US-OR-LANE", "US-OR-LANE", "US-OR"),
        ("US-OR-TRIMET", "US-OR-TRIMET", "US-OR"),
    ];

    /// <summary>
    /// Gets the taxes, each with whom it applies to.
    /// </summary>
    /// <returns>The taxes.</returns>
    public static IEnumerable<IncomeTaxCoverage> Create()
    {
        foreach (var state in _unemployment)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = "US-" + state, TaxCode = $"US-{state}-SUI", Category = IncomeTaxCategories.Unemployment };
        }

        foreach (var (category, taxCodes) in _programs)
        {
            foreach (var taxCode in taxCodes)
            {
                yield return new IncomeTaxCoverage { Jurisdiction = taxCode[..5], TaxCode = taxCode, Category = category };
            }
        }

        foreach (var (taxCode, category) in _optional)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = taxCode[..5], TaxCode = taxCode, Category = category, Optional = true };
        }

        foreach (var (taxCode, jurisdiction, collectedBy) in _districts)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = jurisdiction, CollectedBy = collectedBy, TaxCode = taxCode, Category = IncomeTaxCategories.SocialInsurance, ByPlaceOfWork = true, Optional = true };
        }
    }

    /// <summary>
    /// Registers the taxes, so an employer registered in a state without a rule for one of them is told.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddUnitedStatesStateWageTaxes(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddIncomeTaxCoverage([.. Create()]);
    }
}
