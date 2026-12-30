using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The worked examples of Publications 15 and 15-T, from tests/fixtures/tax/US/&lt;year&gt;/examples.json, with the shipped
/// federal rules. The publications' examples use the wage bracket tables; the shipped rules use the percentage method,
/// which gives a bracket's printed amount at its middle, so a wage elsewhere in a bracket may differ by a few dollars.
/// </summary>
public sealed class FederalWorkedExampleTests
{
    // Half of the widest bracket of a monthly table, at 12%, and the table's rounding to a dollar.
    private const decimal BracketTolerance = 6m;

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task SupplementalPayNotNamed_IsWithheldOnAsOnePayment(string year)
    {
        var example = Example(year, "p15-s7-example1");
        var form = OlderForm(example["input"]!["allowances"]!.GetValue<int>());

        await AssertNearAsync(example["expected"]!["firstMonthWithholding"]!, year, form, 12, Number(example["input"]!["regularWages"]!));
        await AssertNearAsync(example["expected"]!["secondMonthWithholding"]!, year, form, 12, Number(example["input"]!["secondMonth"]!["combined"]!));
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task ABonusWithAPeriodsPay_IsTheDifferenceTheAggregateMethodGives(string year)
    {
        var example = Example(year, "p15-s7-example2");
        var regular = Number(example["input"]!["regularWages"]!);
        var bonus = Number(example["input"]!["bonus"]!);

        await AssertNearAsync(example["expected"]!["regularWithholding"]!, year, NewForm(), 12, regular);
        await AssertNearAsync(example["expected"]!["combinedWithholding"]!, year, NewForm(), 12, regular, bonus);

        // The bonus paid on its own, after the period's pay: what is left of the combined tax.
        var paid = await FederalTaxAsync(year, NewForm(), 12, regular);
        var later = await FederalTaxAsync(year, NewForm(), 12, 0, bonus, SupplementalWithholdingMethod.Aggregate, new IncomeTaxToDate { PeriodTaxableIncome = regular, PeriodTax = paid });

        Assert.InRange(later, Number(example["expected"]!["bonusWithholding"]!) - BracketTolerance, Number(example["expected"]!["bonusWithholding"]!) + BracketTolerance);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task ASecondBonusInThePeriod_CountsWhatTheFirstWasWithheldOn(string year)
    {
        var example = Example(year, "p15-s7-example4");
        var input = example["input"]!;
        var before = Number(input["regularWages"]!) + Number(input["firstBonus"]!);
        var paid = await FederalTaxAsync(year, NewForm(), 12, before);
        var second = await FederalTaxAsync(year, NewForm(), 12, 0, Number(input["secondBonus"]!), SupplementalWithholdingMethod.Aggregate, new IncomeTaxToDate { PeriodTaxableIncome = before, PeriodTax = paid });
        var expected = Number(example["expected"]!["secondBonusWithholding"]!);

        await AssertNearAsync(example["expected"]!["combinedWithholding"]!, year, NewForm(), 12, Number(example["expected"]!["combinedWages"]!));
        Assert.InRange(second, expected - BracketTolerance, expected + BracketTolerance);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task TheFlatRate_IsExact(string year)
    {
        var example = Example(year, "p15-s7-example3");
        var tax = await FederalTaxAsync(year, NewForm(), 12, 0, Number(example["input"]!["bonus"]!), SupplementalWithholdingMethod.Flat);

        Assert.Equal(Number(example["expected"]!["bonusWithholding"]!), tax);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task ANonresidentAlien_HasTheTablesAmountAddedForWithholdingOnly(string year)
    {
        var example = Example(year, "p15t-nonresident-alien");
        var form = OlderForm(example["input"]!["allowances"]!.GetValue<int>());

        form["NonresidentAlien"] = "true";

        await AssertNearAsync(example["expected"]!["withholding"]!, year, form, 52, Number(example["input"]!["wages"]!));

        // The amount added isn't wages: social security is on what was paid.
        var result = await CalculateAsync(year, form, 52, Number(example["input"]!["wages"]!));

        Assert.Equal(Number(example["input"]!["wages"]!), result.Lines.Single(line => line.TaxCode == "US-SS-EE").TaxableIncome);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task WagesASuccessorsPredecessorPaid_CountTowardTheWageBase(string year)
    {
        var example = Example(year, "p15-s9-successor-employer");
        var wageBase = Number(example["input"]!["socialSecurityWageBase"]!);
        var earlier = Number(example["input"]!["wagesPaidByPredecessor"]!);
        var result = await CalculateAsync(year, NewForm(), 1, wageBase, toDate: new() { ["US-SS-EE"] = new IncomeTaxToDate { YearTaxableIncome = earlier }, ["US-SS-ER"] = new IncomeTaxToDate { YearTaxableIncome = earlier } });

        Assert.All(result.Lines.Where(line => line.TaxCode is "US-SS-EE" or "US-SS-ER"), line => Assert.Equal(Number(example["expected"]!["remainingSocialSecurityWages"]!), line.TaxableIncome));
        Assert.Equal(wageBase, result.Lines.Single(line => line.TaxCode == "US-MED-EE").TaxableIncome);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2027")]
    public async Task TheEmployeesShare_IsThePublicationsRate(string year)
    {
        var example = Example(year, "p15-s9-farm-employer-pays-employee-share");
        var result = await CalculateAsync(year, NewForm(), 12, Number(example["input"]!["wages"]!));

        Assert.Equal(Number(example["expected"]!["employeeShare"]!), result.Lines.Where(line => line.TaxCode is "US-SS-EE" or "US-MED-EE").Sum(line => line.Amount));
    }

    private static async Task AssertNearAsync(JsonNode printed, string year, Dictionary<string, string> form, int periods, decimal wages, decimal bonus = 0)
    {
        var tax = await FederalTaxAsync(year, form, periods, wages, bonus);
        var expected = Number(printed);

        Assert.True(Math.Abs(tax - expected) <= BracketTolerance, $"Printed {expected}, calculated {tax}.");
    }

    private static async Task<decimal> FederalTaxAsync(string year, Dictionary<string, string> form, int periods, decimal wages, decimal bonus = 0, SupplementalWithholdingMethod method = SupplementalWithholdingMethod.Aggregate, IncomeTaxToDate toDate = null)
    {
        var result = await CalculateAsync(year, form, periods, wages, bonus, method, toDate is null ? null : new() { ["US-FIT"] = toDate });

        return Math.Round(result.Lines.Where(line => line.TaxCode == "US-FIT").Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero);
    }

    private static async Task<IncomeTaxResult> CalculateAsync(string year, Dictionary<string, string> form, int periods, decimal wages, decimal bonus = 0, SupplementalWithholdingMethod method = SupplementalWithholdingMethod.Aggregate, Dictionary<string, IncomeTaxToDate> toDate = null)
    {
        var request = new IncomeTaxRequest
        {
            RegisteredJurisdictions = ["US"],
            HomeJurisdictions = ["US"],
            WorkJurisdictions = ["US"],
            Elections = [new() { Jurisdiction = "US", Values = form }],
            PayDate = new DateOnly(int.Parse(year, CultureInfo.InvariantCulture), 6, 15),
            PeriodsPerYear = periods,
            SupplementalMethod = method,
            Currency = "USD",
        };

        foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, IncomeTaxCategories.Unemployment })
        {
            request.Income[category] = wages;
            request.SupplementalIncome[category] = bonus;
        }

        foreach (var (code, amounts) in toDate ?? [])
        {
            request.TaxesToDate[code] = amounts;
        }

        return await ShippedTaxRules.Read($"united-states-{year}").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);
    }

    private static Dictionary<string, string> NewForm()
        => new(StringComparer.Ordinal) { [UnitedStatesIncomeTax.Fields.FormYear] = "2020", [UnitedStatesIncomeTax.Fields.FilingStatus] = UnitedStatesIncomeTax.FilingStatuses.Single };

    private static Dictionary<string, string> OlderForm(int allowances)
        => new(StringComparer.Ordinal)
        {
            [UnitedStatesIncomeTax.Fields.FormYear] = "2019",
            [UnitedStatesIncomeTax.Fields.FilingStatus] = UnitedStatesIncomeTax.FilingStatuses.Single,
            [UnitedStatesIncomeTax.Fields.Allowances] = allowances.ToString(CultureInfo.InvariantCulture),
        };

    private static decimal Number(JsonNode value)
        => decimal.Parse(value.ToString(), CultureInfo.InvariantCulture);

    private static JsonNode Example(string year, string id)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "US", year, "examples.json")))!["examples"]!
            .AsArray().Single(example => example!["id"]!.GetValue<string>() == id)!;
}
