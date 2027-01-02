using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The U.S. territories: Guam and the U.S. Virgin Islands take the federal income tax as their own, the Northern Mariana
/// Islands takes it less its wage and salary tax, and the federal income tax leaves out the work whose employer
/// withholds for a territory (26 U.S.C. 3401(a)(8)).
/// </summary>
public sealed class TerritoryIncomeTaxTests
{
    private static readonly Dictionary<string, string> _certificate = new(StringComparer.Ordinal) { ["FilingStatus"] = "Single" };

    [Theory]
    [InlineData("US-GU", 2026)]
    [InlineData("US-GU", 2027)]
    [InlineData("US-VI", 2026)]
    [InlineData("US-VI", 2027)]
    public async Task GuamAndTheVirginIslands_TakeWhatTheFederalTaxWouldBe_InItsPlace(string territory, int year)
    {
        var mainland = await CalculateAsync("US-TX", year, 2500m);
        var result = await CalculateAsync(territory, year, 2500m);

        Assert.True(Tax(mainland, "US-FIT") > 0m);
        Assert.Equal(Tax(mainland, "US-FIT"), Tax(result, territory + "-SIT"));
        Assert.DoesNotContain(result.Lines, line => line.TaxCode == "US-FIT");
        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode is "US-FIT" or "US-FUTA");

        // Social Security and Medicare are the federal ones there too.
        Assert.Equal(Tax(mainland, "US-SS-EE"), Tax(result, "US-SS-EE"));
    }

    // The biweekly rows of the Division's table: the rate of the row is on all of the wages.
    [Theory]
    [InlineData(38, 0)]
    [InlineData(192, 3.84)]
    [InlineData(400, 16)]
    [InlineData(500, 20)]
    [InlineData(700, 35)]
    [InlineData(1200, 84)]
    [InlineData(1800, 144)]
    [InlineData(2000, 180)]
    public async Task TheNorthernMarianasWageTax_IsOneRateOnAllOfThePay(decimal wages, decimal expected)
        => Assert.Equal(expected, Tax(await CalculateAsync("US-MP", 2027, wages), "US-MP-WST"), 2);

    [Theory]
    [InlineData(700)]
    [InlineData(2000)]
    [InlineData(6000)]
    public async Task TheNorthernMarianasIncomeTax_IsTheFederalAmountLessTheWageTax_NeverBelowZero(decimal wages)
    {
        var federal = Tax(await CalculateAsync("US-TX", 2027, wages), "US-FIT");
        var result = await CalculateAsync("US-MP", 2027, wages);

        Assert.Equal(Math.Max(0m, federal - Tax(result, "US-MP-WST")), Tax(result, "US-MP-SIT"), 2);
        Assert.DoesNotContain(result.Lines, line => line.TaxCode == "US-FIT");
    }

    [Theory]
    [InlineData("US-GU", false)]
    [InlineData("US-MP", false)]
    [InlineData("US-VI", true)]
    [InlineData("US-PR", true)]
    public async Task FederalUnemploymentTax_IsOwedOnlyInTheTerritoriesTheLawNames(string territory, bool owed)
        => Assert.Equal(owed, Tax(await CalculateAsync(territory, 2027, 1000m), "US-FUTA") > 0m);

    [Fact]
    public async Task WorkSplitWithTheMainland_IsTaxedFederallyForTheMainlandsPartOnly()
    {
        var request = Request("US-GU", 2027, 3000m);

        request.RegisteredJurisdictions = ["US", "US-GU", "US-TX"];
        request.Places = [new IncomeTaxPlace { Jurisdictions = ["US", "US-GU"], Share = 0.6m }, new IncomeTaxPlace { Jurisdictions = ["US", "US-TX"], Share = 0.4m }];

        var all = Tax(await CalculateAsync("US-TX", 2027, 3000m), "US-FIT");
        var federal = Tax(await CalculateAsync(request, "united-states-2027", "us-gu-2027"), "US-FIT");

        Assert.InRange(federal, 0.01m, all - 0.01m);
    }

    [Fact]
    public async Task AnEmployerNotRegisteredInTheTerritory_StillWithholdsTheFederalTax()
    {
        var request = Request("US-GU", 2027, 2500m);

        request.RegisteredJurisdictions = ["US", "US-TX"];

        Assert.True(Tax(await CalculateAsync(request, "united-states-2027", "us-gu-2027"), "US-FIT") > 0m);
    }

    private static Task<IncomeTaxResult> CalculateAsync(string state, int year, decimal wages)
        => state == "US-TX"
            ? CalculateAsync(Request(state, year, wages), $"united-states-{year}")
            : CalculateAsync(Request(state, year, wages), $"united-states-{year}", $"us-{state[3..].ToLowerInvariant()}-{year}");

    private static Task<IncomeTaxResult> CalculateAsync(IncomeTaxRequest request, params string[] recipes)
        => ShippedTaxRules.Read(recipes).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

    private static decimal Tax(IncomeTaxResult result, string code)
        => result.Lines.Where(line => line.TaxCode == code).Sum(line => line.Amount);

    private static IncomeTaxRequest Request(string state, int year, decimal wages)
        => new()
        {
            PayDate = new DateOnly(year, 6, 15),
            PeriodsPerYear = 26,
            Currency = "USD",
            RegisteredJurisdictions = ["US", state],
            HomeJurisdictions = ["US", state],
            WorkJurisdictions = ["US", state],
            Elections = [new IncomeTaxElection { Jurisdiction = "US", Values = _certificate }, new IncomeTaxElection { Jurisdiction = state, Values = _certificate }],
            Income = new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                [IncomeTaxCategories.IncomeTax] = wages,
                [IncomeTaxCategories.SocialInsurance] = wages,
                [IncomeTaxCategories.Unemployment] = wages,
            },
        };
}
