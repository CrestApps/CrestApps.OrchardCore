using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The District of Columbia, North Carolina for 2026, and the cities whose rules follow each city's own page: who owes
/// the tax, on what, and at which amount it starts.
/// </summary>
public sealed class NewCityAndStateTaxTests
{
    // Two allowances of $165 off $2,000 for two weeks, annualized: $43,420, over the $40,000 row at 6.5%.
    [Theory]
    [InlineData(2026)]
    [InlineData(2027)]
    public async Task TheDistrictOfColumbia_TakesTheAllowancesOff_AndTaxesItsResidentsOnly(int year)
    {
        var resident = await CalculateAsync(Request("US-DC", year, 2000m, ("Allowances", "2")));
        var commuter = Request("US-DC", year, 2000m);

        commuter.HomeJurisdictions = ["US", "US-VA"];

        Assert.Equal((2200m + (3420m * 0.065m)) / 26m, Tax(resident, "US-DC-SIT"), 0);
        Assert.Equal(0m, Tax(await CalculateAsync(commuter), "US-DC-SIT"));
    }

    // (52,000 - 12,750 - 2,500) x 4.09% / 26 = 57.81.
    [Fact]
    public async Task NorthCarolina2026_TakesTheDeductionAndTheAllowanceOff()
    {
        var result = await CalculateAsync(Request("US-NC", 2026, 2000m, ("FilingStatus", "Single"), ("Allowances", "1")));

        Assert.Equal(58m, Tax(result, "US-NC-SIT"), 0);
    }

    [Theory]
    [InlineData("2026-06-30", 1203.99, 0)]
    [InlineData("2026-06-30", 1204, 5.30)]
    [InlineData("2026-07-01", 1244, 0)]
    [InlineData("2026-07-01", 1244.01, 5.47)]
    [InlineData("2027-06-30", 2000, 8.80)]
    public async Task EugenesEmployeeTax_StartsAtTheAmountOfTheChart_AndIsOnAllOfThePay(string payDate, decimal pay, decimal expected)
    {
        var request = Request("US-OR", 2026, pay);

        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);
        request.WorkJurisdictions = ["US", "US-OR", "US-OR-EUGENE"];

        var result = await CalculateAsync(request);

        Assert.Equal(expected, Tax(result, "US-OR-EUGENE-EIT"), 2);
        Assert.Equal(Math.Round(pay * 0.0021m, 2), Tax(result, "US-OR-EUGENE-PET"), 2);
    }

    [Theory]
    [InlineData("US-MI-DETROIT", "US-MI-DETROIT", "US-MI-DETROIT-R", 0.024)]
    [InlineData("US-MI-DETROIT", "US-MI-TROY", "US-MI-DETROIT-NR", 0.012)]
    public async Task Detroit_TaxesAtTheResidentsOrTheNonresidentsRate_AfterTheExemptions(string work, string home, string code, decimal rate)
    {
        var request = Request("US-MI", 2026, 2000m);

        request.WorkJurisdictions = ["US", "US-MI", work];
        request.HomeJurisdictions = ["US", "US-MI", home];
        request.Elections.Add(new IncomeTaxElection { Jurisdiction = "US-MI-DETROIT", Values = new Dictionary<string, string>(StringComparer.Ordinal) { ["Exemptions"] = "2" } });

        var result = await CalculateAsync(request);
        var line = Assert.Single(result.Lines, line => line.Jurisdiction == "US-MI-DETROIT");

        Assert.Equal(code, line.TaxCode);
        Assert.Equal((2000m - (2 * 600m / 26m)) * rate, line.Amount, 2);
    }

    [Fact]
    public async Task Detroit2027_StopsThePay_UntilTheYearsGuideIsOut()
    {
        var request = Request("US-MI", 2027, 2000m);

        request.WorkJurisdictions = request.HomeJurisdictions = ["US", "US-MI", "US-MI-DETROIT"];

        Assert.Contains((await CalculateAsync(request)).Problems, problem => problem.TaxCode?.StartsWith("US-MI-DETROIT", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("ALBION", 0.01, 600)]
    [InlineData("BATTLECREEK", 0.01, 750)]
    [InlineData("BENTONHARBOR", 0.01, 750)]
    [InlineData("EASTLANSING", 0.01, 600)]
    [InlineData("FLINT", 0.01, 600)]
    [InlineData("GRANDRAPIDS", 0.015, 600)]
    [InlineData("HAMTRAMCK", 0.01, 600)]
    [InlineData("HIGHLANDPARK", 0.02, 600)]
    [InlineData("IONIA", 0.01, 700)]
    [InlineData("JACKSON", 0.01, 600)]
    [InlineData("LANSING", 0.01, 600)]
    [InlineData("MUSKEGON", 0.01, 600)]
    [InlineData("PONTIAC", 0.01, 600)]
    [InlineData("PORTHURON", 0.01, 600)]
    [InlineData("PORTLAND", 0.01, 1000)]
    [InlineData("SAGINAW", 0.015, 750)]
    [InlineData("SPRINGFIELD", 0.01, 750)]
    [InlineData("WALKER", 0.01, 600)]
    public async Task AMichiganCity_TaxesResidentsAtItsRate_AndOthersAtHalf_AfterItsExemptions(string city, decimal rate, decimal exemption)
    {
        foreach (var year in new[] { 2026, 2027 })
        {
            var resident = MichiganRequest(year, city, city);
            var commuter = MichiganRequest(year, "TROY", city);
            var taxed = 2000m - (2 * exemption / 26m);

            Assert.Equal(taxed * rate, Tax(await CalculateAsync(resident), $"US-MI-{city}-R"), 2);
            Assert.Equal(0m, Tax(await CalculateAsync(resident), $"US-MI-{city}-NR"));
            Assert.Equal(taxed * rate / 2, Tax(await CalculateAsync(commuter), $"US-MI-{city}-NR"), 2);
        }
    }

    // The guides of Saginaw and Walker, and Form 5469 for Detroit: the place of work takes its nonresident rate, and the
    // home its own rate less that one, never less than its own rate for nonresidents.
    [Theory]
    [InlineData("SAGINAW", "FLINT", 0.01, 0.005)]
    [InlineData("SAGINAW", "GRANDRAPIDS", 0.0075, 0.0075)]
    [InlineData("SAGINAW", "DETROIT", 0.0075, 0.012)]
    [InlineData("WALKER", "GRANDRAPIDS", 0.005, 0.0075)]
    [InlineData("LANSING", "EASTLANSING", 0.005, 0.005)]
    [InlineData("DETROIT", "HIGHLANDPARK", 0.014, 0.01)]
    public async Task AMichiganResident_WhoWorksInAnotherTaxingCity_PaysBothWithoutPayingTwice(string home, string work, decimal homeRate, decimal workRate)
    {
        var request = MichiganRequest(2026, home, work);

        foreach (var election in request.Elections)
        {
            election.Values = new Dictionary<string, string>(StringComparer.Ordinal) { ["Exemptions"] = "0" };
        }

        var result = await CalculateAsync(request);

        Assert.Equal(2000m * homeRate, Tax(result, $"US-MI-{home}-R"), 2);
        Assert.Equal(2000m * workRate, Tax(result, $"US-MI-{work}-NR"), 2);
    }

    // The credit is for the wages both cities tax: half of the work in Detroit leaves half of Saginaw's credit.
    [Fact]
    public async Task AMichiganResident_WhoWorksPartOfThePeriodInAnotherCity_GetsTheCreditOfThatPartOnly()
    {
        var request = MichiganRequest(2026, "SAGINAW", "DETROIT");

        foreach (var election in request.Elections)
        {
            election.Values = new Dictionary<string, string>(StringComparer.Ordinal) { ["Exemptions"] = "0" };
        }

        request.Places =
        [
            new IncomeTaxPlace { Jurisdictions = ["US", "US-MI", "US-MI-DETROIT"], Share = 0.5m },
            new IncomeTaxPlace { Jurisdictions = ["US", "US-MI", "US-MI-SAGINAW"], Share = 0.5m },
        ];

        var result = await CalculateAsync(request);

        Assert.Equal(1000m * 0.012m, Tax(result, "US-MI-DETROIT-NR"), 2);
        Assert.Equal((2000m * 0.015m) - (1000m * 0.0075m), Tax(result, "US-MI-SAGINAW-R"), 2);
    }

    // The city's regulations print an amount for each pay period, which a year's 52 weeks give but for a cent.
    [Theory]
    [InlineData("2026-05-16", 52, 2)]
    [InlineData("2026-05-17", 52, 5)]
    [InlineData("2027-01-15", 26, 10)]
    [InlineData("2027-01-15", 24, 10.83)]
    [InlineData("2027-01-15", 12, 21.66)]
    public async Task WeirtonsFee_IsTheAmountTheCityPrintsForThePayPeriod(string payDate, int periods, decimal expected)
    {
        var request = Request("US-WV", 2026, 2000m);

        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);
        request.PeriodsPerYear = periods;
        request.WorkJurisdictions = ["US", "US-WV", "US-WV-WEIRTON"];

        Assert.Equal(expected, Tax(await CalculateAsync(request), "US-WV-WEIRTON-OPT-EE"), 2);
    }

    [Theory]
    [InlineData("US-MO-KANSASCITY", "US-MO-KANSASCITY-EIT", 20)]
    [InlineData("US-AL-BIRMINGHAM", "US-AL-BIRMINGHAM-EIT", 20)]
    [InlineData("US-PA-PITTSBURGH", "US-PA-PITTSBURGH-PET", 11)]
    [InlineData("US-WV-CHARLESTON", "US-WV-CHARLESTON-OPT-EE", 6)]
    [InlineData("US-WV-PARKERSBURG", "US-WV-PARKERSBURG-OPT-EE", 5)]
    [InlineData("US-WV-WHEELING", "US-WV-WHEELING-OPT-EE", 4)]
    [InlineData("US-CO-GLENDALE", "US-CO-GLENDALE-OPT-EE", 5)]
    [InlineData("US-CO-GLENDALE", "US-CO-GLENDALE-OPT-ER", 5)]
    [InlineData("US-CO-SHERIDAN", "US-CO-SHERIDAN-OPT-EE", 3)]
    [InlineData("US-CO-SHERIDAN", "US-CO-SHERIDAN-OPT-ER", 3)]
    public async Task ACitysTax_IsOwedForTheWorkThere_AndNotElsewhere(string city, string code, decimal expected)
    {
        var there = Request(city[..5], 2027, 2000m);
        var elsewhere = Request(city[..5], 2027, 2000m);

        there.WorkJurisdictions = ["US", city[..5], city];

        Assert.Equal(expected, Tax(await CalculateAsync(there), code), 2);
        Assert.Equal(0m, Tax(await CalculateAsync(elsewhere), code));
    }

    [Theory]
    [InlineData("US-CO-GLENDALE", 750, 0)]
    [InlineData("US-CO-GLENDALE", 750.01, 10)]
    [InlineData("US-CO-SHERIDAN", 500, 0)]
    [InlineData("US-CO-SHERIDAN", 500.01, 6)]
    public async Task AColoradoCitysTax_StartsOverTheMonthsAmount(string city, decimal pay, decimal expected)
    {
        var request = Request("US-CO", 2027, pay);

        request.PeriodsPerYear = 12;
        request.WorkJurisdictions = ["US", "US-CO", city];

        Assert.Equal(expected, (await CalculateAsync(request)).Lines.Where(line => line.Jurisdiction == city).Sum(line => line.Amount));
    }

    // Nevada 0.05% of the unemployment wage base, Rhode Island 0.21%, and its disability insurance of the employee.
    [Theory]
    [InlineData("US-NV", 2027, "US-NV-CEP", 0.0005)]
    [InlineData("US-RI", 2027, "US-RI-JDF", 0.0021)]
    [InlineData("US-RI", 2026, "US-RI-TDI", 0.011)]
    [InlineData("US-RI", 2027, "US-RI-TDI", 0.012)]
    [InlineData("US-MN", 2027, "US-MN-PFML-ER", 0.0044)]
    public async Task AStateProgram_IsTakenAtTheAgencysRate(string state, int year, string code, decimal rate)
        => Assert.Equal(2000m * rate, Tax(await CalculateAsync(Request(state, year, 2000m)), code), 2);

    private static Task<IncomeTaxResult> CalculateAsync(IncomeTaxRequest request)
        => ShippedTaxRules.Read($"us-{request.RegisteredJurisdictions.First()[3..].ToLowerInvariant()}-{request.PayDate.Year}").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

    private static IncomeTaxRequest MichiganRequest(int year, string home, string work)
    {
        var request = Request("US-MI", year, 2000m);

        request.HomeJurisdictions = ["US", "US-MI", "US-MI-" + home];
        request.WorkJurisdictions = ["US", "US-MI", "US-MI-" + work];

        foreach (var city in new[] { home, work }.Distinct(StringComparer.Ordinal))
        {
            request.Elections.Add(new IncomeTaxElection { Jurisdiction = "US-MI-" + city, Values = new Dictionary<string, string>(StringComparer.Ordinal) { ["Exemptions"] = "2" } });
        }

        return request;
    }

    private static decimal Tax(IncomeTaxResult result, string code)
        => result.Lines.Where(line => line.TaxCode == code).Sum(line => line.Amount);

    private static IncomeTaxRequest Request(string state, int year, decimal pay, params (string Name, string Value)[] certificate)
        => new()
        {
            PayDate = new DateOnly(year, 6, 15),
            PeriodsPerYear = 26,
            Currency = "USD",
            RegisteredJurisdictions = [state],
            HomeJurisdictions = ["US", state],
            WorkJurisdictions = ["US", state],
            Elections = [new IncomeTaxElection { Jurisdiction = state, Values = certificate.ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal) }],
            Income = new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                [IncomeTaxCategories.IncomeTax] = pay,
                [IncomeTaxCategories.SocialInsurance] = pay,
                [IncomeTaxCategories.Unemployment] = pay,
            },
        };
}
