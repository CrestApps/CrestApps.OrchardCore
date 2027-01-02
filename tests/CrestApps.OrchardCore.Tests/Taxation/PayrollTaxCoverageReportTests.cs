using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The payroll tax coverage page: for a year, which taxes a site has rules for, and from which day one is missing.
/// </summary>
public sealed class PayrollTaxCoverageReportTests
{
    private const int Year = 2027;

    [Fact]
    public void ATaxWithARuleForTheWholeYear_IsNotMissing()
    {
        var tax = Tax(Rule("US-GA-SIT", "2027-01-01", "2027-12-31"));

        Assert.Null(tax.MissingFrom);
        Assert.Equal(IncomeTaxEvidence.Compared, tax.Evidence);
        Assert.Equal(["us-ga-guide"], tax.SourceIds);
    }

    [Fact]
    public void ATaxWithNoRule_IsMissingFromTheYearsFirstDay()
    {
        Assert.Equal(new DateOnly(2027, 1, 1), Tax().MissingFrom);
        Assert.Equal(new DateOnly(2027, 1, 1), Tax(Rule("US-GA-SIT", "2026-01-01", "2026-12-31")).MissingFrom);
    }

    [Theory]
    [InlineData("2027-06-30", "2027-07-01", null)]
    [InlineData("2027-06-30", "2027-08-01", "2027-07-01")]
    public void TwoVersionsOfAYear_AreMissingOnlyForTheDaysBetweenThem(string firstEnds, string secondStarts, string missing)
        => Assert.Equal(missing is null ? null : DateOnly.Parse(missing, System.Globalization.CultureInfo.InvariantCulture), Tax(Rule("US-GA-SIT", secondStarts, null), Rule("US-GA-SIT", "2027-01-01", firstEnds)).MissingFrom);

    [Fact]
    public void ATaxRepealed_IsNotMissing()
    {
        var repealed = Rule("US-GA-SIT", "2026-01-01", "2026-12-31");

        repealed.EndsForGood = true;

        Assert.Null(Tax(repealed).MissingFrom);
    }

    [Fact]
    public void ARuleTurnedOff_DoesNotCount()
    {
        var off = Rule("US-GA-SIT", "2027-01-01", "2027-12-31");

        off.Enabled = false;

        Assert.NotNull(Tax(off).MissingFrom);
    }

    [Fact]
    public void TheEvidenceOfAYear_IsItsWeakestVersions()
    {
        var entered = Rule("US-GA-SIT", "2027-07-01", "2027-12-31");

        entered.Evidence = IncomeTaxEvidence.Entered;

        Assert.Equal(IncomeTaxEvidence.Entered, Tax(Rule("US-GA-SIT", "2027-01-01", "2027-06-30"), entered).Evidence);
    }

    [Fact]
    public void ACitysTax_IsUnderItsState_AndARuleNoPackExpectsIsListedToo()
    {
        var own = Rule("US-GA-ATLANTA-OWN", "2027-01-01", null);

        own.Jurisdiction = "US-GA-ATLANTA";

        var report = PayrollTaxCoverageReport.Create(
            [
                new IncomeTaxCoverage { Jurisdiction = "US-NY-NYC", CollectedBy = "US-NY", TaxCode = "US-NY-NYC-RES" },
                new IncomeTaxCoverage { Jurisdiction = "US-NY", TaxCode = "US-NY-SIT" },
            ],
            [own],
            Year);

        Assert.Equal(["US-GA", "US-NY"], report.Select(row => row.Jurisdiction));
        Assert.Equal("US-GA-ATLANTA-OWN", Assert.Single(report[0].Taxes).TaxCode);
        Assert.True(report[0].Taxes[0].IsOptional);
        Assert.Equal(["US-NY-NYC-RES", "US-NY-SIT"], report[1].Taxes.Select(tax => tax.TaxCode));
    }

    [Fact]
    public void ATax_IsMissingFromItsFirstDay_AndNotInAYearItIsntOwedIn()
    {
        var tax = new IncomeTaxCoverage { Jurisdiction = "US-GA", TaxCode = "US-GA-SIT", EffectiveFrom = new DateOnly(2027, 7, 1) };

        Assert.Equal(new DateOnly(2027, 7, 1), Assert.Single(Assert.Single(PayrollTaxCoverageReport.Create([tax], [], Year)).Taxes).MissingFrom);
        Assert.Empty(PayrollTaxCoverageReport.Create([tax], [], Year - 1));

        // A rule until the tax's last day leaves nothing missing.
        tax.EffectiveTo = new DateOnly(2027, 9, 30);

        Assert.Null(Assert.Single(Assert.Single(PayrollTaxCoverageReport.Create([tax], [Rule("US-GA-SIT", "2027-07-01", "2027-09-30")], Year)).Taxes).MissingFrom);
    }

    private static PayrollTaxCoverageLine Tax(params IncomeTaxRule[] rules)
        => Assert.Single(Assert.Single(PayrollTaxCoverageReport.Create([new IncomeTaxCoverage { Jurisdiction = "US-GA", TaxCode = "US-GA-SIT" }], rules, Year)).Taxes);

    private static IncomeTaxRule Rule(string taxCode, string from, string to)
        => new()
        {
            Name = taxCode,
            TaxCode = taxCode,
            Jurisdiction = "US-GA",
            Enabled = true,
            EffectiveFrom = DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
            EffectiveTo = to is null ? null : DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture),
            Evidence = IncomeTaxEvidence.Compared,
            SourceId = "us-ga-guide",
        };
}
