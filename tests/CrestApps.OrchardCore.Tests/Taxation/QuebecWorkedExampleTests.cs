using System.Globalization;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The shipped Quebec rules of 2027 against the examples Revenu Québec prints in TP-1015.F-V (2027-01), appendices 1 to 3:
/// a person paid 4,100 every two weeks through the year, and retroactive pay.
/// </summary>
public sealed class QuebecWorkedExampleTests
{
    // The example takes 15% of the 250 a pay put in labour-sponsored funds off the tax. The rules don't work that credit
    // out, so the pays that have it are compared with the printed tax before it.
    private const decimal FundsCredit = 37.50m;

    [Theory]
    [InlineData(18, "249.82", "0", "459.73", true)]
    [InlineData(19, "114.84", "48", "454.68", true)]
    [InlineData(20, "0", "164", "436.10", true)]
    [InlineData(21, "0", "164", "436.10", true)]
    [InlineData(22, "0", "52", "494.88", false)]
    [InlineData(23, "0", "0", "504.76", false)]
    public async Task APayOfTheYear_IsWhatTheExamplePrints(int period, string pension, string secondPension, string tax, bool hasFundsCredit)
    {
        var request = Request(26, 3900m, 4100m, 0m, 0m, claim: 21830m);
        var before = (period - 1) * 4100m;

        // Appendix 3: what the earlier pays contributed.
        var contributed = Math.Min(4611.60m, (period - 1) * 249.82m);
        var second = period switch { <= 19 => 0m, 20 => 48m, 21 => 212m, 22 => 376m, _ => 428m };

        request.YearIncome[IncomeTaxCategories.SocialInsurance] = before;
        request.TaxesToDate[CanadaIncomeTax.TaxCodes.Qpp] = new IncomeTaxToDate { YearTax = contributed, YearTaxableIncome = before };
        request.TaxesToDate[CanadaIncomeTax.TaxCodes.Qpp2] = new IncomeTaxToDate { YearTax = second };

        var amounts = await AmountsAsync(request);

        Assert.Equal(Amount(pension), amounts[CanadaIncomeTax.TaxCodes.Qpp].Sum());
        Assert.Equal(Amount(secondPension), amounts[CanadaIncomeTax.TaxCodes.Qpp2].Sum());
        Assert.Equal(Amount(tax) + (hasFundsCredit ? FundsCredit : 0m), amounts[CanadaIncomeTax.TaxCodes.QuebecIncomeTax].Sum());
    }

    [Fact]
    public async Task RetroactivePay_IsWithheldOnAsTheExamplePrints()
    {
        // Appendix 2: 1,500 a week less 100 to a pension plan, and 4,000 of retroactive pay less 400. The claim is above the
        // salary's tax, so what is left is the tax on the retroactive pay.
        var amounts = await AmountsAsync(Request(52, 1400m, 1500m, 3600m, 4000m, claim: 90_000m));

        Assert.Equal(676.49m, amounts[CanadaIncomeTax.TaxCodes.QuebecIncomeTax].Sum());
    }

    private static decimal Amount(string value)
        => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static async Task<ILookup<string, decimal>> AmountsAsync(IncomeTaxRequest request)
    {
        var result = await ShippedTaxRules.Read("canada-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Empty(result.Problems);

        return result.Lines.ToLookup(line => line.TaxCode, line => Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero), StringComparer.Ordinal);
    }

    private static IncomeTaxRequest Request(int periods, decimal taxable, decimal pensionable, decimal lumpSum, decimal pensionableLumpSum, decimal claim)
    {
        var election = new IncomeTaxElection { Jurisdiction = CanadaIncomeTax.Quebec };

        election.Values[CanadaIncomeTax.Fields.ClaimAmount] = claim.ToString(CultureInfo.InvariantCulture);

        var request = new IncomeTaxRequest
        {
            RegisteredJurisdictions = [CanadaIncomeTax.Jurisdiction, CanadaIncomeTax.Quebec],
            WorkJurisdictions = [CanadaIncomeTax.Quebec],
            HomeJurisdictions = [CanadaIncomeTax.Quebec],
            PayDate = new DateOnly(2027, 10, 15),
            PeriodsPerYear = periods,
            Currency = "CAD",
            Elections = [election],
        };

        request.Income[IncomeTaxCategories.IncomeTax] = taxable;
        request.SupplementalIncome[IncomeTaxCategories.IncomeTax] = lumpSum;

        foreach (var category in new[] { IncomeTaxCategories.SocialInsurance, CanadaIncomeTax.Categories.InsurableEarnings })
        {
            request.Income[category] = pensionable;
            request.SupplementalIncome[category] = pensionableLumpSum;
        }

        return request;
    }
}
