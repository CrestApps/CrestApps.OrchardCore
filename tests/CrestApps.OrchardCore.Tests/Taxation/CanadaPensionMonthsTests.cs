using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// CPP and QPP of a person who starts late, stops, or moves between Quebec and another province in the year. Every figure
/// is read from the shipped rules.
/// </summary>
public sealed class CanadaPensionMonthsTests
{
    private const decimal Pay = 4000m;

    private static readonly ShippedTaxRules _shipped = ShippedTaxRules.Read("canada-2026");

    [Theory]
    [InlineData(null, null, 12, 1, 12)]
    [InlineData("2026-07-01", null, 6, 7, 12)]
    [InlineData(null, "2026-04-30", 4, 1, 4)]
    [InlineData("2026-03-15", "2026-09-02", 7, 3, 9)]
    [InlineData("2025-05-01", "2027-02-01", 12, 1, 12)]
    [InlineData("2027-01-01", null, 0, 13, 12)]
    [InlineData(null, "2025-12-31", 0, 1, 0)]
    [InlineData("2026-09-01", "2026-03-01", 0, 9, 3)]
    public void TheMonths_AreThoseBetweenTheDatesOfTheCertificate(string from, string to, int count, int first, int last)
    {
        var months = ContributionMonths.Of(Certificate(from, to), 2026);

        Assert.Equal((first, last, count), (months.First, months.Last, months.Count));
        Assert.Equal(count / 12m, months.Share);
    }

    [Theory]
    [InlineData("CA-ON", CanadaIncomeTax.TaxCodes.Cpp)]
    [InlineData(CanadaIncomeTax.Quebec, CanadaIncomeTax.TaxCodes.Qpp)]
    public async Task OutsideTheMonths_ThereIsNoContribution_AndTheYearsMostIsForTheMonths(string province, string plan)
    {
        var most = Rule(plan).YearlyMaximum.Value;
        var before = Request(province, new DateOnly(2026, 6, 26));
        var after = Request(province, new DateOnly(2026, 7, 10));
        var end = Request(province, new DateOnly(2026, 12, 24));

        foreach (var request in new[] { before, after, end })
        {
            request.Elections = [Certificate("2026-07-01", null)];
        }

        // Five of the six months' most is already taken: only the rest of the half is left.
        var half = Math.Round(most / 2m, 2, MidpointRounding.AwayFromZero);

        end.TaxesToDate[plan] = new IncomeTaxToDate { YearTax = half - 10m };
        end.TaxesToDate[plan + "-ER"] = new IncomeTaxToDate { YearTax = half - 10m };

        Assert.Equal(0m, await TaxAsync(before, plan));
        Assert.Equal(0m, await TaxAsync(before, plan + "-ER"));
        Assert.True(await TaxAsync(after, plan) > 10m);
        Assert.Equal(10m, await TaxAsync(end, plan));
        Assert.Equal(10m, await TaxAsync(end, plan + "-ER"));
    }

    [Fact]
    public async Task WhoStopsPaying_HasNoMoreContributions_AndNoOtherChange()
    {
        var request = Request("CA-ON", new DateOnly(2026, 5, 15));

        request.Elections = [Certificate(null, "2026-04-30")];

        Assert.Equal(0m, await TaxAsync(request, CanadaIncomeTax.TaxCodes.Cpp));
        Assert.True(await TaxAsync(request, CanadaIncomeTax.TaxCodes.EmploymentInsurance) > 0);
    }

    [Theory]
    [InlineData("CA-ON", CanadaIncomeTax.Quebec, CanadaIncomeTax.TaxCodes.Cpp, CanadaIncomeTax.TaxCodes.Qpp)]
    [InlineData(CanadaIncomeTax.Quebec, "CA-ON", CanadaIncomeTax.TaxCodes.Qpp, CanadaIncomeTax.TaxCodes.Cpp)]
    public async Task WhoMovesBetweenQuebecAndAnotherProvince_PaysTheYearOnce(string from, string to, string left, string joined)
    {
        Assert.NotEqual(from, to);

        // All of the year's contributory earnings were already contributed on in the province left: none is left.
        var done = Request(to, new DateOnly(2026, 12, 11));

        done.TaxesToDate[left] = new IncomeTaxToDate { YearTax = Rule(left).YearlyMaximum.Value };
        done.TaxesToDate[left + "-ER"] = new IncomeTaxToDate { YearTax = Rule(left).YearlyMaximum.Value };

        Assert.Equal(0m, await TaxAsync(done, joined));
        Assert.Equal(0m, await TaxAsync(done, joined + "-ER"));

        // All but 1,000 dollars of them: what is left is at the new plan's rate.
        var almost = Request(to, new DateOnly(2026, 12, 11));

        almost.TaxesToDate[left] = new IncomeTaxToDate { YearTax = Rule(left).YearlyMaximum.Value - (1000m * Rule(left).Rate.Value / 100m) };

        Assert.Equal(1000m * Rule(joined).Rate.Value / 100m, await TaxAsync(almost, joined), 1);
    }

    [Fact]
    public async Task ASecondPayOfAPeriod_HasNoSecondBasicExemption()
    {
        var first = Request("CA-ON", new DateOnly(2026, 3, 13));
        var second = Request("CA-ON", new DateOnly(2026, 3, 13));

        second.TaxesToDate[CanadaIncomeTax.TaxCodes.Cpp] = new IncomeTaxToDate { YearTaxableIncome = Pay, PeriodTaxableIncome = Pay };

        var rate = Rule(CanadaIncomeTax.TaxCodes.Cpp).Rate.Value / 100m;

        Assert.Equal(Math.Round(Pay * rate, 2, MidpointRounding.AwayFromZero), await TaxAsync(second, CanadaIncomeTax.TaxCodes.Cpp));
        Assert.True(await TaxAsync(first, CanadaIncomeTax.TaxCodes.Cpp) < Pay * rate);
    }

    private static IncomeTaxRule Rule(string code)
        => _shipped.Rules.Single(rule => rule.TaxCode == code);

    private static IncomeTaxElection Certificate(string from, string to)
    {
        var certificate = new IncomeTaxElection { Jurisdiction = CanadaIncomeTax.Jurisdiction };

        if (from is not null)
        {
            certificate.Values[CanadaIncomeTax.Fields.ContributionsFrom] = from;
        }

        if (to is not null)
        {
            certificate.Values[CanadaIncomeTax.Fields.ContributionsTo] = to;
        }

        return certificate;
    }

    private static async Task<decimal> TaxAsync(IncomeTaxRequest request, string code)
    {
        var result = await _shipped.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Empty(result.Problems);

        return Math.Round(result.Lines.Where(line => line.TaxCode == code).Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero);
    }

    private static IncomeTaxRequest Request(string province, DateOnly payDate)
    {
        var request = new IncomeTaxRequest
        {
            RegisteredJurisdictions = [CanadaIncomeTax.Jurisdiction, CanadaIncomeTax.Quebec],
            WorkJurisdictions = [province],
            HomeJurisdictions = [province],
            PayDate = payDate,
            PeriodsPerYear = 26,
            Currency = "CAD",
        };

        foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, CanadaIncomeTax.Categories.InsurableEarnings })
        {
            request.Income[category] = Pay;
        }

        return request;
    }
}
