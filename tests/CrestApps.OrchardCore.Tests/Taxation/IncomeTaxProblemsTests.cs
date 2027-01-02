using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// A tax that may be owed and wasn't calculated is a problem, not a silence: its rule ended, there is none, or what it
/// needs isn't known.
/// </summary>
public sealed class IncomeTaxProblemsTests
{
    private static readonly DateOnly _lastDayOf2026 = new(2026, 12, 31);
    private static readonly DateOnly _firstDayOf2027 = new(2027, 1, 1);

    [Fact]
    public async Task TheDayAfterTheFederalRulesEnd_EachTaxIsAProblem()
    {
        var provider = ShippedTaxRules.Read("united-states-2026").Provider();

        Assert.Empty(await ProblemsAsync(provider, Employee(_lastDayOf2026, ["US"])));

        var problems = await ProblemsAsync(provider, Employee(_firstDayOf2027, ["US"]));

        Assert.Equal(["US-FIT", "US-FUTA", "US-MED-ADD", "US-MED-EE", "US-MED-ER", "US-SS-EE", "US-SS-ER"], problems.Select(problem => problem.TaxCode));
        Assert.All(problems, problem => Assert.Equal(IncomeTaxProblemCodes.RuleEnded, problem.Code));
    }

    [Fact]
    public async Task AContractorWithheldOn_MissesOnlyBackupWithholding()
    {
        var provider = ShippedTaxRules.Read("united-states-2026").Provider();
        var request = Employee(_firstDayOf2027, ["US"]);

        request.IncomeKind = IncomeKind.Contractor;
        request.ContractorWithholding = true;

        Assert.Equal("US-BWH", Assert.Single(await ProblemsAsync(provider, request)).TaxCode);

        request.ContractorWithholding = false;

        Assert.Empty(await ProblemsAsync(provider, request));
    }

    [Fact]
    public async Task TheNextYearsRecipe_ClearsEveryProblem_AndKeepsThePast()
    {
        var provider = ShippedTaxRules.Read("united-states-2026", "united-states-2027").Provider();

        Assert.Empty(await ProblemsAsync(provider, Employee(_lastDayOf2026, ["US"])));
        Assert.Empty(await ProblemsAsync(provider, Employee(_firstDayOf2027, ["US"])));
    }

    [Theory]
    [InlineData("CA-ON", new[] { "CA" }, 8)]
    [InlineData("CA-QC", new[] { "CA", "CA-QC" }, 11)]
    public async Task TheDayAfterTheCanadianRulesEnd_EachTaxOfTheProvinceIsAProblem(string province, string[] registrations, int count)
    {
        var provider = ShippedTaxRules.Read("canada-2026").Provider();
        var request = Employee(_firstDayOf2027, registrations);

        request.HomeJurisdictions = ["CA", province];
        request.WorkJurisdictions = ["CA", province];

        var problems = await ProblemsAsync(provider, request);

        Assert.Equal(count, problems.Count);
        Assert.All(problems, problem => Assert.Equal(IncomeTaxProblemCodes.RuleEnded, problem.Code));

        request.PayDate = _lastDayOf2026;

        Assert.Empty(await ProblemsAsync(provider, request));
    }

    [Fact]
    public async Task ATaxThatEndedForGood_OrWasTurnedOff_IsNoProblem()
    {
        var shipped = ShippedTaxRules.Read("united-states-2026");

        shipped.Rules.Single(rule => rule.TaxCode == "US-FIT").EndsForGood = true;
        shipped.Rules.Single(rule => rule.TaxCode == "US-FUTA").Enabled = false;

        var codes = (await ProblemsAsync(shipped.Provider(), Employee(_firstDayOf2027, ["US"]))).Select(problem => problem.TaxCode).ToList();

        Assert.Equal(5, codes.Count);
        Assert.DoesNotContain("US-FIT", codes);
        Assert.DoesNotContain("US-FUTA", codes);
    }

    [Fact]
    public async Task ARuleEnteredByHandWithNoLastDay_DoesntHideTheOnesThatEnded()
    {
        var shipped = ShippedTaxRules.Read("united-states-2026");

        shipped.Rules.Add(Rule("US-TX-SUI", "US-TX", new DateOnly(2020, 1, 1), null));

        var request = Employee(_firstDayOf2027, ["US", "US-TX"]);

        request.HomeJurisdictions = ["US", "US-TX"];

        Assert.Equal(7, (await ProblemsAsync(shipped.Provider(), request)).Count);
    }

    [Fact]
    public async Task ATaxThatOnlyStartsLater_IsInformation_AndAGapBetweenVersionsIsAProblem()
    {
        var shipped = new ShippedTaxRules();

        shipped.Rules.Add(Rule("XX-NEW", "XX", _firstDayOf2027, null));
        shipped.Rules.Add(Rule("XX-GAP", "XX", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)));
        shipped.Rules.Add(Rule("XX-GAP", "XX", new DateOnly(2026, 8, 1), null));

        var result = await shipped.Provider().CalculateAsync(Employee(new DateOnly(2026, 7, 15), ["XX"]), TestContext.Current.CancellationToken);

        Assert.Equal("XX-GAP", Assert.Single(result.Problems).TaxCode);
        Assert.Contains("XX-NEW", Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.Empty(await ProblemsAsync(shipped.Provider(), Employee(new DateOnly(2026, 8, 1), ["XX"])));
    }

    [Fact]
    public async Task AnEndedCityRule_IsNotHiddenByAnotherCitysRuleInTheSameGroup()
    {
        var shipped = new ShippedTaxRules();
        var home = Rule("US-MI-DETROIT-R", "US-MI-DETROIT", new DateOnly(2026, 1, 1), _lastDayOf2026);
        var work = Rule("US-MI-FLINT-N", "US-MI-FLINT", new DateOnly(2026, 1, 1), null);

        home.Residency = IncomeTaxResidency.Resident;
        work.Residency = IncomeTaxResidency.Nonresident;
        home.CollectedBy = work.CollectedBy = "US-MI";
        home.ExclusiveGroup = work.ExclusiveGroup = "city";
        home.GroupPriority = 1;
        work.GroupPriority = 2;
        shipped.Rules.AddRange([home, work]);

        var request = Employee(_firstDayOf2027, ["US-MI"]);

        request.HomeJurisdictions = ["US", "US-MI", "US-MI-DETROIT"];
        request.WorkJurisdictions = ["US", "US-MI", "US-MI-FLINT"];

        // The state's own taxes are missing too: they are other problems.
        Assert.Equal("US-MI-DETROIT-R", Assert.Single(await ProblemsAsync(shipped.Provider(), request), problem => problem.Code == IncomeTaxProblemCodes.RuleEnded).TaxCode);
    }

    [Fact]
    public async Task AnEmployerWithoutThePacksRules_MissesEachTaxThePackShips()
    {
        var problems = await ProblemsAsync(new ShippedTaxRules().Provider(), Employee(_firstDayOf2027, ["US"]));

        Assert.Equal(["US-FIT", "US-FUTA", "US-MED-ADD", "US-MED-EE", "US-MED-ER", "US-SS-EE", "US-SS-ER"], problems.Select(problem => problem.TaxCode));
        Assert.All(problems, problem => Assert.Equal(IncomeTaxProblemCodes.NoRuleForJurisdiction, problem.Code));
    }

    [Fact]
    public async Task ACountryNoPackKnows_GivesAWarning_NeverAProblem()
    {
        var result = await new ShippedTaxRules().Provider().CalculateAsync(Employee(_firstDayOf2027, ["DE"]), TestContext.Current.CancellationToken);

        Assert.Empty(result.Problems);
        Assert.Contains("registered in DE", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APersonWithNoHomeAndNoPlaceOfWork_IsAProblem_AndNoStateTaxesThem()
    {
        var shipped = ShippedTaxRules.Read("united-states-2027");

        shipped.Rules.Add(Rule("US-MI-SIT", "US-MI", _firstDayOf2027, null));
        shipped.Rules.Add(Rule("US-VA-SIT", "US-VA", _firstDayOf2027, null));

        var request = Employee(_firstDayOf2027, ["US", "US-MI", "US-VA"]);

        request.HomeJurisdictions = [];
        request.WorkJurisdictions = [];

        var result = await shipped.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(["US-MI", "US-VA"], result.Problems.Where(problem => problem.Code == IncomeTaxProblemCodes.NoPlaceOfWork).Select(problem => problem.Jurisdiction));
        Assert.DoesNotContain(result.Lines, line => line.Jurisdiction != "US");
    }

    private static async Task<List<IncomeTaxProblem>> ProblemsAsync(IIncomeTaxProvider provider, IncomeTaxRequest request)
    {
        var asked = await provider.GetProblemsAsync(request, TestContext.Current.CancellationToken);
        var calculated = await provider.CalculateAsync(request, TestContext.Current.CancellationToken);

        // Asking without the amounts gives the same answer as calculating.
        Assert.Equal(asked, calculated.Problems);

        return [.. asked.OrderBy(problem => problem.TaxCode, StringComparer.Ordinal)];
    }

    private static IncomeTaxRequest Employee(DateOnly payDate, string[] registrations)
        => new()
        {
            RegisteredJurisdictions = [.. registrations],
            PayDate = payDate,
            PeriodsPerYear = 26,
            HomeJurisdictions = ["US"],
            WorkJurisdictions = [],
            Income = new Dictionary<string, decimal>
            {
                [IncomeTaxCategories.IncomeTax] = 2000,
                [IncomeTaxCategories.SocialInsurance] = 2000,
                [IncomeTaxCategories.Unemployment] = 2000,
            },
        };

    private static IncomeTaxRule Rule(string code, string jurisdiction, DateOnly from, DateOnly? to)
        => new()
        {
            ItemId = code + from.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture),
            Name = code,
            TaxCode = code,
            Jurisdiction = jurisdiction,
            Category = IncomeTaxCategories.IncomeTax,
            Method = "Percentage",
            Rate = 1m,
            Enabled = true,
            EffectiveFrom = from,
            EffectiveTo = to,
        };
}
