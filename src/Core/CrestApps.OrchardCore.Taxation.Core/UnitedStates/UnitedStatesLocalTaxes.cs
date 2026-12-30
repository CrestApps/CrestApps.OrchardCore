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
        "US-DE-WILMINGTON-EIT", "US-MI-DETROIT-R", "US-MO-KANSASCITY-EIT", "US-MO-STLOUIS-EIT", "US-PA-PHILADELPHIA-R",
    ];

    // Cities whose tax is only on work done there: an occupational tax or a service fee.
    private static readonly string[] _citiesOfWork =
    [
        "US-AL-BIRMINGHAM-EIT", "US-CO-DENVER-OPT-EE", "US-CO-DENVER-OPT-ER", "US-CO-GLENDALE-OPT-EE", "US-CO-GREENWOODVILLAGE-OPT-EE",
        "US-CO-SHERIDAN-OPT-EE", "US-WV-CHARLESTON-OPT-EE", "US-WV-HUNTINGTON-OPT-EE", "US-WV-MORGANTOWN-OPT-EE", "US-WV-PARKERSBURG-OPT-EE",
        "US-WV-WEIRTON-OPT-EE", "US-WV-WHEELING-OPT-EE",
    ];

    // Kentucky's occupational license fees, on work done in the place. More places have one: the state's register has 229
    // districts, and those here are the ones whose wage rate was read, with the largest of the others.
    private static readonly string[] _kentucky =
    [
        "ADAIRCOUNTY-EIT", "ASHLAND-EIT", "BOONECOUNTY-EIT", "BOONECOUNTY-MH", "BOONECOUNTY-SCHOOLS", "BOURBONCOUNTY-EIT", "BOWLINGGREEN-EIT",
        "BRANDENBURG-EIT", "CAMPBELLCOUNTY-EIT", "CAMPBELLSVILLE-EIT", "CARROLLCOUNTY-EIT", "COVINGTON-EIT", "CRITTENDENCOUNTY-EIT",
        "DAVIESSCOUNTY-EIT", "DAYTON-EIT", "ELIZABETHTOWN-EIT", "FLORENCE-EIT", "FRANKFORT-EIT", "FRANKLIN-EIT", "GEORGETOWN-EIT", "GLASGOW-EIT",
        "GRANTCOUNTY-EIT", "HARDINCOUNTYINDUSTRIALTAXDISTRICT-EIT", "HARRODSBURG-EIT", "HARTCOUNTY-EIT", "HAZARD-EIT", "HENDERSON-EIT",
        "HOPKINSVILLE-EIT", "IRVINGTON-EIT", "KENTONCOUNTY-EIT", "LEXINGTON-EIT", "LEXINGTON-SCHOOLS", "LOUISVILLE-NR", "LOUISVILLE-R",
        "MADISONCOUNTY-EIT", "MCCRACKENCOUNTY-EIT", "MONTGOMERYCOUNTY-EIT", "NEWPORT-EIT", "NICHOLASVILLE-EIT", "OWENSBORO-EIT", "PADUCAH-EIT",
        "RICHMOND-EIT", "ROBERTSONCOUNTY-EIT", "ROCKCASTLECOUNTY-EIT", "RUSSELL-EIT", "SALEM-EIT", "SCOTTCOUNTY-EIT", "SHELBYCOUNTY-EIT",
        "SPRINGFIELD-EIT", "VINEGROVE-EIT", "WALTON-EIT", "WARRENCOUNTY-EIT", "WESTBUECHEL-EIT", "WHITESVILLE-EIT",
    ];

    // Employers' taxes (-PET, on what the employer pays for work in the city) and those only some people owe.
    private static readonly string[] _optional =
    [
        "US-CO-AURORA-OPT-EE", "US-DE-WILMINGTON-OPT-ER", "US-MO-STLOUIS-PET", "US-NJ-JERSEYCITY-PET", "US-NJ-NEWARK-PET", "US-OR-EUGENE-EE", "US-OR-EUGENE-ER", "US-OR-METRO-SHS", "US-OR-MULTNOMAH-PFA", "US-PA-PITTSBURGH-PET",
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

        foreach (var taxCode in _citiesOfWork.Concat(_kentucky.Select(code => "US-KY-" + code)))
        {
            yield return new IncomeTaxCoverage { Jurisdiction = PlaceOf(taxCode), CollectedBy = taxCode[..5], TaxCode = taxCode, Category = IncomeTaxCategories.SocialInsurance, ByPlaceOfWork = true };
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

        // Nearly every Ohio municipality has an income tax, and Kentucky's register has 229 districts.
        services.Configure<IncomeTaxCoverageOptions>(options => options.StatesWithUnlistedPlaces.UnionWith(["US-KY", "US-OH"]));

        return services.AddIncomeTaxCoverage([.. Create()]);
    }

    private static string PlaceOf(string taxCode)
        => string.Join('-', taxCode.Split('-').Take(3));
}
