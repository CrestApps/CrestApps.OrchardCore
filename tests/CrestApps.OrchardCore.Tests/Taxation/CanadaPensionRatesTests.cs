using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The CPP and QPP rates of a year come from its rules: a rule without one it needs stops the tax and names it.
/// </summary>
public sealed class CanadaPensionRatesTests
{
    [Theory]
    [InlineData("CA-ON", "CA-FIT", CanadaIncomeTax.Parameters.CppRate)]
    [InlineData("CA-ON", "CA-ON-PIT", CanadaIncomeTax.Parameters.CppBaseRate)]
    [InlineData(CanadaIncomeTax.Quebec, "CA-FIT", CanadaIncomeTax.Parameters.QppRate)]
    [InlineData(CanadaIncomeTax.Quebec, "CA-QC-PIT", CanadaIncomeTax.Parameters.QppBaseRate)]
    public async Task ARuleWithoutARateItNeeds_IsAProblem(string province, string taxCode, string parameter)
    {
        var problem = Assert.Single(await ProblemsAsync(province, taxCode, parameter, paidInto: null));

        Assert.Equal((IncomeTaxProblemCodes.NoParameter, taxCode), (problem.Code, problem.TaxCode));
        Assert.Contains(parameter, problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOtherPlansRate_IsNeededOnlyByWhoPaidIntoIt()
    {
        Assert.Empty(await ProblemsAsync("CA-ON", "CA-ON-PIT", CanadaIncomeTax.Parameters.QppRate, paidInto: null));

        var problem = Assert.Single(await ProblemsAsync("CA-ON", "CA-ON-PIT", CanadaIncomeTax.Parameters.QppRate, CanadaIncomeTax.TaxCodes.Qpp));

        Assert.Equal((IncomeTaxProblemCodes.NoParameter, "CA-ON-PIT"), (problem.Code, problem.TaxCode));
    }

    private static async Task<IEnumerable<IncomeTaxProblem>> ProblemsAsync(string province, string taxCode, string without, string paidInto)
    {
        var shipped = ShippedTaxRules.Read("canada-2027");

        foreach (var rule in shipped.Rules.Where(rule => rule.TaxCode == taxCode))
        {
            Assert.True(rule.Parameters.Remove(without));
        }

        var request = new IncomeTaxRequest
        {
            RegisteredJurisdictions = [CanadaIncomeTax.Jurisdiction, CanadaIncomeTax.Quebec],
            WorkJurisdictions = [province],
            HomeJurisdictions = [province],
            PayDate = new DateOnly(2027, 3, 12),
            PeriodsPerYear = 26,
            Currency = "CAD",
        };

        foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, CanadaIncomeTax.Categories.InsurableEarnings })
        {
            request.Income[category] = 4000m;
        }

        if (paidInto is not null)
        {
            request.TaxesToDate[paidInto] = new IncomeTaxToDate { YearTax = 500m };
        }

        return (await shipped.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Problems;
    }
}
