using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the shipped rules of Colorado and Massachusetts do beside their agencies' tables and examples: the federal form
/// and the state's own one, and a bonus that passes the surtax threshold with the year's pay.
/// </summary>
public sealed class ColoradoAndMassachusettsTests
{
    [Fact]
    public async Task Colorado_ExemptOnTheFederalForm_CountsOnlyWithoutADr0004()
    {
        var exempt = Election("US", ("FormYear", "2020"), ("FilingStatus", "Single"), ("Exempt", "true"));

        Assert.Equal(0m, await TaxAsync("co", 2027, 2000m, 0m, exempt));

        // The DR 0004 is worked out whatever the federal form says: 52,000 at the brackets = 925 + 27,000 at 4.2% = 2,059 / 26.
        Assert.Equal(79.19m, await TaxAsync("co", 2027, 2000m, 0m, exempt, Election("US-CO", ("DeductionAmount", "0"))));
    }

    [Fact]
    public async Task Colorado_WithNoForm_IsSingle()
        => Assert.Equal(
            await TaxAsync("co", 2027, 2000m, 0m, Election("US", ("FormYear", "2020"), ("FilingStatus", "Single"))),
            await TaxAsync("co", 2027, 2000m, 0m));

    [Fact]
    public async Task Massachusetts_NoWithholdingUnder8000_IsForSomeoneWhoClaimsAnExemption()
    {
        // 300 every two weeks is 7,800 a year. With no exemptions: 300 - 22.95 of Social Security and Medicare, at 5%.
        Assert.Equal(13.85m, await TaxAsync("ma", 2026, 300m, 0m));
        Assert.Equal(0m, await TaxAsync("ma", 2026, 300m, 0m, Election("US-MA", ("Exemptions", "1"))));
    }

    [Fact]
    public async Task Massachusetts_HeadOfHouseholdAndBlindness_ComeOffTheTax()
    {
        var plain = await TaxAsync("ma", 2026, 2000m, 0m, Election("US-MA", ("Exemptions", "2")));
        var less = await TaxAsync("ma", 2026, 2000m, 0m, Election("US-MA", ("Exemptions", "2"), ("HeadOfHousehold", "true"), ("SpecialExemptions", "2")));

        // 52,000 - 2,000 - 5,400 = 44,600 at 5% / 26; then 4.62 and twice 4.23 less.
        Assert.Equal(85.77m, plain);
        Assert.Equal(plain - 4.62m - 8.46m, less);
    }

    [Fact]
    public async Task Massachusetts_ABonus_IsTaxedOverTheYear_PaidApartOrWithTheRegularPay()
    {
        var certificate = Election("US-MA", ("Exemptions", "1"));
        var regular = await TaxAsync("ma", 2026, 79000m, 0m, 12, 0m, certificate);

        // The circular's example, page 13: 9% of 183,850 and 5% of 166,150.
        Assert.Equal(24854m, await TaxAsync("ma", 2026, 79000m, 350000m, 12, 0m, certificate) - regular);

        // A second one the same year is all over the threshold.
        Assert.Equal(900m, await TaxAsync("ma", 2026, 79000m, 10000m, 12, 350000m, certificate) - regular);

        // An ordinary salary's bonus is at 5%, never at the 9% a year of such months would reach.
        var ordinary = await TaxAsync("ma", 2026, 6000m, 0m, 12, 0m, certificate);

        Assert.Equal(5000m, await TaxAsync("ma", 2026, 6000m, 100000m, 12, 0m, certificate) - ordinary);
    }

    [Fact]
    public async Task Massachusetts_ABonusWithNoRegularPay_IsTaxedInFull()
        => Assert.Equal(250m, await TaxAsync("ma", 2026, 0m, 5000m, 12, 0m, Election("US-MA", ("Exemptions", "3"))));

    [Fact]
    public async Task Massachusetts_2027_StopsUntilTheFinalCircular()
    {
        var result = await ShippedTaxRules.Read("united-states-2027").Provider().CalculateAsync(Request("US-MA", 2027, 2000m, 0m, 26, 0m, []), TestContext.Current.CancellationToken);

        Assert.Contains(result.Problems, problem => problem.TaxCode == "US-MA-SIT");
    }

    private static Task<decimal> TaxAsync(string state, int year, decimal regular, decimal bonus, params IncomeTaxElection[] elections)
        => TaxAsync(state, year, regular, bonus, 26, 0m, elections);

    private static async Task<decimal> TaxAsync(string state, int year, decimal regular, decimal bonus, int periods, decimal earlierBonuses, params IncomeTaxElection[] elections)
    {
        var code = $"US-{state.ToUpperInvariant()}";
        var shipped = ShippedTaxRules.Read($"us-{state}-{year}");

        shipped.Rules.AddRange(ShippedTaxRules.Read($"united-states-{year}").Rules.Where(rule => rule.TaxCode is "US-SS-EE" or "US-MED-EE"));

        var result = await shipped.Provider().CalculateAsync(Request(code, year, regular, bonus, periods, earlierBonuses, elections), TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode == $"{code}-SIT");

        return Math.Round(result.Lines.Where(line => line.TaxCode == $"{code}-SIT").Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero);
    }

    private static IncomeTaxRequest Request(string state, int year, decimal regular, decimal bonus, int periods, decimal earlierBonuses, IncomeTaxElection[] elections)
        => new()
        {
            RegisteredJurisdictions = ["US", state],
            HomeJurisdictions = ["US", state],
            WorkJurisdictions = ["US", state],
            Elections = [.. elections],
            PayDate = new DateOnly(year, 3, 15),
            PeriodsPerYear = periods,
            Income = Wages(regular),
            SupplementalIncome = Wages(bonus),
            YearSupplementalIncome = Wages(earlierBonuses),
            Currency = "USD",
        };

    private static Dictionary<string, decimal> Wages(decimal amount)
        => amount == 0m ? [] : new(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = amount, [IncomeTaxCategories.SocialInsurance] = amount };

    private static IncomeTaxElection Election(string jurisdiction, params (string Name, string Value)[] values)
        => new() { Jurisdiction = jurisdiction, Values = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal) };
}
