using System.Globalization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the shipped rules of Kentucky and Rhode Island do beyond the wages their agencies print amounts for: Rhode
/// Island's exemption that ends at a limit, its surtax of 2027, and a bonus in either state.
/// </summary>
public sealed class KentuckyAndRhodeIslandTests
{
    [Theory]
    // Two exemptions are worth nothing over the limit: 154.56 + 5.99% of 6,000 - 3,586.
    [InlineData(2026, "6000", "2", "299.16")]
    // At the limit of 2027 one exemption still counts: 159.61 + 5.99% of 5,775.96 - 19.23 - 3,703. A cent more, and it doesn't.
    [InlineData(2027, "5775.96", "1", "282.63")]
    [InlineData(2027, "5775.97", "1", "283.78")]
    // The surtax: 1,089.74 + 6.99% of 20,000 - 19,231.
    [InlineData(2027, "20000", "0", "1143.49")]
    public async Task RhodeIsland_HighWeeklyWages(int year, string wages, string allowances, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync("ri", year, Amount(wages), 0m, 52, ("Allowances", allowances)));

    [Theory]
    [InlineData("ri", 2026, "59.90")]
    [InlineData("ri", 2027, "69.90")]
    [InlineData("ky", 2026, "35")]
    [InlineData("ky", 2027, "35")]
    public async Task ABonusWithheldOnAtAFlatRate_IsTaxedAtTheStatesRate(string state, int year, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync(state, year, 2000m, 1000m, 26) - await TaxAsync(state, year, 2000m, 0m, 26));

    [Theory]
    [InlineData("ri")]
    [InlineData("ky")]
    public async Task SomeoneExempt_HasNothingWithheld(string state)
        => Assert.Equal(0m, await TaxAsync(state, 2027, 2000m, 0m, 26, ("Exempt", "true")));

    private static async Task<decimal> TaxAsync(string state, int year, decimal regular, decimal bonus, int periods, params (string Name, string Value)[] certificate)
    {
        var jurisdiction = $"US-{state.ToUpperInvariant()}";
        var result = await ShippedTaxRules.Read($"us-{state}-{year}").Provider().CalculateAsync(
            new IncomeTaxRequest
            {
                RegisteredJurisdictions = ["US", jurisdiction],
                HomeJurisdictions = ["US", jurisdiction],
                WorkJurisdictions = ["US", jurisdiction],
                Elections = [new() { Jurisdiction = jurisdiction, Values = certificate.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal) }],
                PayDate = new DateOnly(year, 3, 15),
                PeriodsPerYear = periods,
                Income = Wages(regular),
                SupplementalIncome = Wages(bonus),
                SupplementalMethod = SupplementalWithholdingMethod.Flat,
                Currency = "USD",
            },
            TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode == $"{jurisdiction}-SIT");

        return Math.Round(result.Lines.Where(line => line.TaxCode == $"{jurisdiction}-SIT").Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero);
    }

    private static decimal Amount(string value)
        => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static Dictionary<string, decimal> Wages(decimal amount)
        => amount == 0m ? [] : new(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = amount };
}
