using System.Globalization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the shipped rules of Michigan and Vermont do beyond the wages Vermont prints amounts for: Michigan's exemptions,
/// Vermont's highest brackets and yearly tables, and a bonus in either state.
/// </summary>
public sealed class MichiganAndVermontTests
{
    [Theory]
    // (2,000 - 2 x 5,900 / 26) x 4.25%, and the same with 2027's 6,100.
    [InlineData(2026, "2", "65.71")]
    [InlineData(2027, "2", "65.06")]
    // Without Form MI-W4 there are no exemptions: 2,000 x 4.25%.
    [InlineData(2026, null, "85")]
    [InlineData(2027, null, "85")]
    public async Task Michigan_TakesTheExemptionsOffThePay(int year, string exemptions, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync("mi", year, 2000m, 0m, 26, exemptions is null ? [] : [("Exemptions", exemptions)]));

    [Theory]
    // The top of the yearly tables: (16,600.93 + 8.75% of 312,000 - 260,225) / 26, and (18,915.55 + 8.75% of 338,000 - 323,825) / 26.
    [InlineData(2026, "12000", "Single", "812.74")]
    [InlineData(2026, "13000", "Married", "775.23")]
    // "Withhold at the higher single rate" is the Single table.
    [InlineData(2026, "12000", "MarriedSingleRate", "812.74")]
    // Without Form W-4VT the Single table applies, with no allowances.
    [InlineData(2026, "12000", null, "812.74")]
    public async Task Vermont_HighBiweeklyWages(int year, string wages, string status, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync("vt", year, Amount(wages), 0m, 26, status is null ? [] : [("FilingStatus", status)]));

    [Theory]
    // The yearly tables: 3.35% of 60,000 - 5,600 - 4,050, and 1,755.40 + 6.60% of 100,000 - 56,450.
    [InlineData("60000", "1", "1686.73")]
    [InlineData("100000", "0", "4629.70")]
    public async Task Vermont_PaidOnceAYear(string wages, string allowances, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync("vt", 2027, Amount(wages), 0m, 1, ("FilingStatus", "Single"), ("Allowances", allowances)));

    [Theory]
    [InlineData("mi", 2026, "42.50")]
    [InlineData("mi", 2027, "42.50")]
    // 30% of the federal 22%.
    [InlineData("vt", 2026, "66")]
    [InlineData("vt", 2027, "66")]
    public async Task ABonusWithheldOnAtAFlatRate_IsTaxedAtTheStatesRate(string state, int year, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync(state, year, 2000m, 1000m, 26) - await TaxAsync(state, year, 2000m, 0m, 26));

    [Theory]
    [InlineData("mi")]
    [InlineData("vt")]
    public async Task SomeoneExempt_HasNothingWithheld(string state)
        => Assert.Equal(0m, await TaxAsync(state, 2026, 2000m, 0m, 26, ("Exempt", "true")));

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
