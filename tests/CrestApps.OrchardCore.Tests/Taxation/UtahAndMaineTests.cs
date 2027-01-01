using System.Globalization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the shipped rules of Utah and Maine do beyond the wages their agencies print amounts for: Maine's standard
/// deduction that ends, its surcharge and its second edition of 2026, and the federal form Utah reads.
/// </summary>
public sealed class UtahAndMaineTests
{
    [Theory]
    // The deduction is gone at 180,400 a year: 4,245 + 7.15% of 182,000 - 66,850, a 26th.
    [InlineData("2027-03-15", "7000", "Single", "480")]
    // Half way it is half of 13,750: 142,900 - 6,875 = 136,025, so 4,245 + 7.15% of 69,175, a year.
    [InlineData("2027-03-15", "142900", "Single", "9191", 1)]
    // The surcharge: 9.15% of what is over 1,030,400 (single) and 1,545,600 (married).
    [InlineData("2027-03-15", "1130400", "Single", "82289", 1)]
    [InlineData("2027-03-15", "1645600", "Married", "118588", 1)]
    // The first edition of 2026 had no surcharge; the revised one was in effect from August 17.
    [InlineData("2026-08-16", "1100000", "Single", "78130", 1)]
    [InlineData("2026-08-17", "1100000", "Single", "80130", 1)]
    [InlineData("2026-08-16", "2000", "Single", "93", 26)]
    [InlineData("2026-08-17", "2000", "Single", "92", 26)]
    public async Task Maine_HighWagesAndEditions(string day, string wages, string status, string expected, int periods = 26)
        => Assert.Equal(Amount(expected), await TaxAsync("me", day, Amount(wages), periods, "US-ME", ("FilingStatus", status)));

    [Fact]
    public async Task Maine_ABonusPaidSeparately_IsTaxedAtFivePercent()
        => Assert.Equal(50m, await TaxAsync("me", "2027-03-15", 2000m, 26, "US-ME", 1000m) - await TaxAsync("me", "2027-03-15", 2000m, 26, "US-ME", 0m));

    [Theory]
    // 4.45% of 52,000, less 970 - 1.3% of 52,000 - 18,696 for a married couple, a 26th; single, the credit of 485 is used up.
    [InlineData("Single", "89")]
    [InlineData("HeadOfHousehold", "89")]
    [InlineData("MarriedFilingJointly", "68")]
    public async Task Utah_ReadsTheStatusOfTheFederalForm(string status, string expected)
        => Assert.Equal(Amount(expected), await TaxAsync("ut", "2027-03-15", 2000m, 26, "US", ("FormYear", "2020"), ("FilingStatus", status)));

    [Theory]
    [InlineData("ut", "US")]
    [InlineData("ut", "US-UT")]
    [InlineData("me", "US-ME")]
    public async Task SomeoneExempt_HasNothingWithheld(string state, string certificate)
        => Assert.Equal(0m, await TaxAsync(state, "2027-03-15", 2000m, 26, certificate, ("Exempt", "true")));

    private static Task<decimal> TaxAsync(string state, string day, decimal wages, int periods, string certificateOf, params (string Name, string Value)[] certificate)
        => TaxAsync(state, day, wages, periods, certificateOf, 0m, certificate);

    private static async Task<decimal> TaxAsync(string state, string day, decimal wages, int periods, string certificateOf, decimal bonus, params (string Name, string Value)[] certificate)
    {
        var jurisdiction = $"US-{state.ToUpperInvariant()}";
        var result = await ShippedTaxRules.Read($"us-{state}-{day[..4]}").Provider().CalculateAsync(
            new IncomeTaxRequest
            {
                RegisteredJurisdictions = ["US", jurisdiction],
                HomeJurisdictions = ["US", jurisdiction],
                WorkJurisdictions = ["US", jurisdiction],
                Elections = [new() { Jurisdiction = certificateOf, Values = certificate.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal) }],
                PayDate = DateOnly.Parse(day, CultureInfo.InvariantCulture),
                PeriodsPerYear = periods,
                Income = Wages(wages),
                SupplementalIncome = Wages(bonus),
                SupplementalMethod = SupplementalWithholdingMethod.Flat,
                Currency = "USD",
            },
            TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode == $"{jurisdiction}-SIT");

        return result.Lines.Where(line => line.TaxCode == $"{jurisdiction}-SIT").Sum(line => line.Amount);
    }

    private static decimal Amount(string value)
        => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static Dictionary<string, decimal> Wages(decimal amount)
        => amount == 0m ? [] : new(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = amount };
}
