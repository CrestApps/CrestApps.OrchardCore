using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The local taxes everyone who lives or works in a place owes, so a pay run says when the site has no rule for one. The
/// rules ship with their state's; a place whose figures could not be read from an official document is here too, for the
/// employer to enter its rule.
/// </summary>
public static class UnitedStatesLocalTaxes
{
    // Taxes that go by a code on the certificate, so the rule of a whole state holds them.
    private static readonly (string TaxCode, bool ByPlaceOfWork, string[] Except)[] _byCode =
    [
        ("US-IN-CIT", false, []),
        ("US-PA-EIT", false, ["US-PA-PHILADELPHIA"]),
        ("US-PA-LST", true, ["US-PA-PHILADELPHIA"]),
    ];

    // Cities with one tax for everyone, or a resident's and a nonresident's rate: the resident's code stands for both.
    private static readonly string[] _cities =
    [
        "US-MO-KANSASCITY-EIT", "US-MO-STLOUIS-EIT", "US-PA-PHILADELPHIA-R",
    ];

    // Employers' taxes (-PET, on what the employer pays for work in the city) and those only some people owe.
    private static readonly string[] _optional =
    [
        "US-MO-STLOUIS-PET", "US-OR-EUGENE-EE", "US-OR-EUGENE-ER", "US-OR-METRO-SHS", "US-OR-MULTNOMAH-PFA", "US-PA-PITTSBURGH-PET",
    ];

    /// <summary>
    /// Gets the local taxes.
    /// </summary>
    /// <returns>The taxes.</returns>
    public static IEnumerable<IncomeTaxCoverage> Create()
    {
        foreach (var (taxCode, byPlaceOfWork, except) in _byCode)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = taxCode[..5], TaxCode = taxCode, ByPlaceOfWork = byPlaceOfWork, ExceptJurisdictions = except };
        }

        foreach (var taxCode in _cities)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = PlaceOf(taxCode), CollectedBy = taxCode[..5], TaxCode = taxCode };
        }

        foreach (var taxCode in _optional)
        {
            yield return new IncomeTaxCoverage { Jurisdiction = PlaceOf(taxCode), CollectedBy = taxCode[..5], TaxCode = taxCode, Category = taxCode.EndsWith("-PET", StringComparison.Ordinal) ? IncomeTaxCategories.SocialInsurance : IncomeTaxCategories.IncomeTax, ByPlaceOfWork = true, Optional = true };
        }
    }

    /// <summary>
    /// Registers the local taxes.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddUnitedStatesLocalTaxCoverage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddIncomeTaxCoverage([.. Create()]);
    }

    private static string PlaceOf(string taxCode)
        => string.Join('-', taxCode.Split('-').Take(3));
}
