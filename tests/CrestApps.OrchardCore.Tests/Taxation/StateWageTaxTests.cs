using System.Text.Json;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The shipped rules of the states' unemployment insurance, disability, paid leave and other wage taxes: each wage base
/// and limit, the rate only the employer has, who is covered and what the employer pays for its people. Every figure
/// comes from the shipped recipes or the recorded facts.
/// </summary>
public sealed class StateWageTaxTests
{
    private const decimal AssignedRate = 2m;

    public static TheoryData<string> Recipes()
        => [.. ShippedTaxRules.Names().Where(name => name.StartsWith("us-", StringComparison.Ordinal))];

    public static TheoryData<string, string> Bases()
    {
        var data = new TheoryData<string, string>();

        foreach (var name in Recipes())
        {
            foreach (var rule in WageTaxes(name.Data).Where(rule => rule.WageBase is not null))
            {
                data.Add(name.Data, rule.TaxCode);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void EveryShippedWageTax_IsOneTheSiteIsExpectedToHave(string recipe)
    {
        var covered = ShippedTaxRules.ShippedExpected().ToDictionary(tax => tax.TaxCode, StringComparer.Ordinal);

        foreach (var rule in WageTaxes(recipe))
        {
            var tax = Assert.Contains(rule.TaxCode, covered);

            Assert.Equal(rule.Jurisdiction, tax.Jurisdiction);
            Assert.Equal(rule.Category, tax.Category);
            Assert.Equal(rule.CollectedBy, tax.CollectedBy);
            Assert.Equal(rule.ByPlaceOfWork, tax.ByPlaceOfWork);
        }
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void TheUnemploymentWageBase_IsTheOneRecordedFromTheAgency(string recipe)
    {
        var (state, year) = (recipe[3..5].ToUpperInvariant(), recipe[6..]);
        var path = Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "US-" + state, "programs.json");

        // Guam and the Northern Mariana Islands run no unemployment insurance.
        if (!File.Exists(path))
        {
            Assert.DoesNotContain(ShippedTaxRules.Read(recipe).Rules, candidate => candidate.Category == IncomeTaxCategories.Unemployment);

            return;
        }

        using var facts = JsonDocument.Parse(File.ReadAllText(path));
        var recorded = facts.RootElement.GetProperty("unemployment").GetProperty("years").GetProperty(year);
        var rule = ShippedTaxRules.Read(recipe).Rules.SingleOrDefault(candidate => candidate.TaxCode == $"US-{state}-SUI");

        // No figures were found: no rule ships, so a pay run stops instead of guessing.
        if (recorded.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(rule);

            return;
        }

        Assert.Equal(recorded.GetProperty("wageBase").GetDecimal(), rule.WageBase);
        Assert.Null(rule.Rate);
        Assert.Equal(IncomeTaxPayerValueKinds.Rate, rule.PayerValue);
    }

    // The whole rate a new employer pays, as the state publishes it. The U.S. Department of Labor's list has the base rate
    // of Colorado without its surcharges, and the construction rate of Wisconsin.
    [Theory]
    [InlineData("us-co-2026", "US-CO-SUI", 3.05)]
    [InlineData("us-co-2027", "US-CO-SUI", 1.7)]
    [InlineData("us-wi-2026", "US-WI-SUI", 3.05)]
    [InlineData("us-wi-2027", "US-WI-SUI", 3.05)]
    [InlineData("us-wv-2026", "US-WV-SUI", 2.511)]
    public void ANewEmployersRate_IsTheStatesWholeRate(string recipe, string taxCode, decimal expected)
        => Assert.Equal(expected, Assert.Single(ShippedTaxRules.Read(recipe).Rules, rule => rule.TaxCode == taxCode).NewPayerValue ?? 0m, 3);

    [Theory]
    [MemberData(nameof(Bases))]
    public async Task AWageBase_TaxesUpToItAndNothingOver(string recipe, string taxCode)
    {
        var rules = ShippedTaxRules.Read(recipe);
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == taxCode);

        async Task<decimal> TaxedAsync(decimal before)
        {
            var request = Request(rules, rule, 1000m);

            request.TaxesToDate[taxCode] = new IncomeTaxToDate { YearTaxableIncome = before };

            var line = Assert.Single((await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines, line => line.TaxCode == taxCode);

            Assert.Equal(1000m, line.SubjectIncome);
            Assert.Equal(line.TaxableIncome * (rule.Rate ?? AssignedRate) / 100m, line.Amount);

            return line.TaxableIncome;
        }

        Assert.Equal(1000m, await TaxedAsync(0m));
        Assert.Equal(1000m, await TaxedAsync(rule.WageBase.Value - 1000m));
        Assert.Equal(400m, await TaxedAsync(rule.WageBase.Value - 400m));
        Assert.Equal(0m, await TaxedAsync(rule.WageBase.Value));
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task WithoutTheEmployersRate_ThePayStops_WhateverANewEmployersRateIs(string recipe)
    {
        var rules = ShippedTaxRules.Read(recipe);

        foreach (var rule in WageTaxes(recipe).Where(rule => rule.PayerValue is IncomeTaxPayerValueKinds.Rate or IncomeTaxPayerValueKinds.HourlyAmount))
        {
            var request = Request(rules, rule, 1000m);

            request.PayerValues = [.. request.PayerValues.Where(value => value.TaxCode != rule.TaxCode)];

            var result = await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

            Assert.DoesNotContain(result.Lines, line => line.TaxCode == rule.TaxCode);
            Assert.Equal(IncomeTaxProblemCodes.NoPayerValue, Assert.Single(result.Problems, problem => problem.TaxCode == rule.TaxCode).Code);
        }
    }

    [Theory]
    [InlineData("us-co-2027", "US-CO-FAMLI", 10)]
    [InlineData("us-ma-2026", "US-MA-PFML", 25)]
    [InlineData("us-ma-2027", "US-MA-PFML", 25)]
    [InlineData("us-md-2027", "US-MD-FAMLI", 15)]
    [InlineData("us-me-2027", "US-ME-PFML", 15)]
    [InlineData("us-or-2027", "US-OR-PFML", 25)]
    [InlineData("us-wa-2027", "US-WA-PFML", 50)]
    public async Task ASmallEmployer_OwesOnlyTheEmployeesPart(string recipe, string program, int fewest)
    {
        var rules = ShippedTaxRules.Read(recipe);
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == program + "-ER");

        async Task<IEnumerable<string>> TaxesAsync(int employees)
        {
            var request = Request(rules, rule, 1000m);

            request.PayerFacts.Employees[rule.Jurisdiction] = employees;

            return (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Select(line => line.TaxCode).Where(code => code.StartsWith(program, StringComparison.Ordinal));
        }

        Assert.Equal([program + "-EE"], await TaxesAsync(fewest - 1));
        Assert.Equal([program + "-EE", program + "-ER"], await TaxesAsync(fewest));
    }

    [Theory]
    [InlineData(9, 0, 0)]
    [InlineData(10, 1.6, 1.6)]
    [InlineData(24, 1.6, 1.6)]
    [InlineData(25, 4, 4)]
    public async Task DelawarePaidLeave_IsForTheLeavesAnEmployerOfThatSizeHasToOffer(int employees, decimal employee, decimal employer)
    {
        var rules = ShippedTaxRules.Read("us-de-2027");
        var request = Request(rules, rules.Rules.First(candidate => candidate.TaxCode == "US-DE-PFMLP-EE"), 1000m);

        request.PayerFacts.Employees["US-DE"] = employees;

        var lines = (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Where(line => line.TaxCode.StartsWith("US-DE-PFML", StringComparison.Ordinal)).ToList();

        Assert.Equal(employee, lines.Where(line => line.Payer == IncomeTaxPayer.Employee).Sum(line => line.Amount), 2);
        Assert.Equal(employer, lines.Where(line => line.Payer == IncomeTaxPayer.Employer).Sum(line => line.Amount), 2);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public async Task MassachusettsMedicalAssistance_IsOwedFromSixEmployees(int employees, bool owed)
    {
        var rules = ShippedTaxRules.Read("us-ma-2026");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-MA-EMAC");
        var request = Request(rules, rule, 1000m);

        request.PayerFacts.Employees[rule.Jurisdiction] = employees;
        request.PayerValues = [.. request.PayerValues.Where(value => value.TaxCode != rule.TaxCode), new IncomeTaxPayerValue { TaxCode = rule.TaxCode, Value = 0.34m }];

        var lines = (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines;

        Assert.Equal(owed ? 3.40m : 0m, lines.Where(line => line.TaxCode == rule.TaxCode).Sum(line => line.Amount));
    }

    [Fact]
    public async Task TheEmployeesPartTheEmployerPays_LeavesThePay_AndCountsTowardItsLimit()
    {
        var rules = ShippedTaxRules.Read("us-ny-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-NY-PFL");
        var full = Math.Round(5000m * rule.Rate.Value / 100m, 2, MidpointRounding.AwayFromZero);

        async Task<(decimal Withheld, decimal Paid)> TaxAsync(decimal percent, decimal withheld = 0m, decimal paid = 0m)
        {
            var request = Request(rules, rule, 5000m);

            request.PayerValues.Add(new IncomeTaxPayerValue { TaxCode = rule.TaxCode, Value = percent });
            request.TaxesToDate[rule.TaxCode] = new IncomeTaxToDate { YearTax = withheld };
            request.TaxesToDate[rule.TaxCode + "-PAID"] = new IncomeTaxToDate { YearTax = paid };

            var lines = (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines;

            Assert.All(lines.Where(line => line.TaxCode == rule.TaxCode + "-PAID"), line => Assert.Equal(IncomeTaxPayer.Employer, line.Payer));

            return (lines.Single(line => line.TaxCode == rule.TaxCode).Amount, lines.SingleOrDefault(line => line.TaxCode == rule.TaxCode + "-PAID")?.Amount ?? 0m);
        }

        Assert.Equal((full, 0m), await TaxAsync(0m));
        Assert.Equal((0m, full), await TaxAsync(100m));

        var (half, other) = await TaxAsync(50m);

        Assert.Equal(full, half + other);
        Assert.InRange(half - other, -0.01m, 0.01m);

        // 10 of the year's limit is left after what both paid.
        Assert.Equal((0m, 10m), await TaxAsync(100m, 100m, rule.YearlyMaximum.Value - 110m));
        Assert.Equal((0m, 0m), await TaxAsync(50m, 100m, rule.YearlyMaximum.Value - 100m));
    }

    [Theory]
    [InlineData("us-hi-2026", "US-HI-TDI")]
    [InlineData("us-hi-2027", "US-HI-TDI")]
    [InlineData("us-ny-2027", "US-NY-DBL")]
    public async Task AWeeksLimit_HoldsForAWeekAndForTwo(string recipe, string taxCode)
    {
        var rules = ShippedTaxRules.Read(recipe);
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == taxCode);
        var request = Request(rules, rule, 9000m);

        foreach (var (periods, weeks) in new[] { (52, 1), (26, 2) })
        {
            request.PeriodsPerYear = periods;

            Assert.Equal(rule.WeeklyMaximum.Value * weeks, Assert.Single((await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines, line => line.TaxCode == taxCode).Amount);
        }
    }

    [Theory]
    [InlineData(26, "2027-03-12", 0)]
    [InlineData(26, "2027-03-26", 1)]
    [InlineData(52, "2027-06-18", 0)]
    [InlineData(52, "2027-06-25", 1)]
    [InlineData(24, "2027-09-15", 0)]
    [InlineData(24, "2027-09-30", 1)]
    [InlineData(12, "2027-11-30", 0)]
    [InlineData(12, "2027-12-31", 1)]
    public async Task AFeeOfAQuarter_IsTakenOnceOnItsLastPay(int periods, string payDate, int times)
    {
        var rules = ShippedTaxRules.Read("us-nm-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-NM-WCFEE-EE");
        var request = Request(rules, rule, 1000m);

        request.PeriodsPerYear = periods;
        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);

        async Task<decimal> FeeAsync()
            => (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Where(line => line.TaxCode == rule.TaxCode).Sum(line => line.Amount);

        Assert.Equal(times * rule.QuarterlyAmount.Value, await FeeAsync());

        // A second pay of the same day takes no second fee.
        request.TaxesToDate[rule.TaxCode] = new IncomeTaxToDate { QuarterTax = rule.QuarterlyAmount.Value };

        Assert.Equal(0m, await FeeAsync());
    }

    [Fact]
    public async Task AnAmountAnHour_IsTheEmployers()
    {
        var rules = ShippedTaxRules.Read("us-wa-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-WA-WC-ER");

        Assert.Equal(AssignedRate * 40m, Assert.Single((await rules.Provider().CalculateAsync(Request(rules, rule, 1000m), TestContext.Current.CancellationToken)).Lines, line => line.TaxCode == rule.TaxCode).Amount);
    }

    [Theory]
    [InlineData("US-OR-TRIMET", null, true)]
    [InlineData("US-OR-LANE", null, false)]
    [InlineData(null, "US-OR-TRIMET", true)]
    [InlineData(null, "US-OR", false)]
    public async Task ADistrictsTax_IsForWorkDoneThere_OrAtHomeWithNoWorkSite(string work, string home, bool owed)
    {
        var rules = ShippedTaxRules.Read("us-or-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-OR-TRIMET");
        var request = Request(rules, rule, 1000m);

        request.WorkJurisdictions = work is null ? [] : ["US", "US-OR", work];
        request.HomeJurisdictions = home is null ? ["US", "US-OR"] : ["US", "US-OR", home];

        var result = await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(owed, result.Lines.Any(line => line.TaxCode == rule.TaxCode));
        Assert.DoesNotContain(result.Problems, problem => problem.Code == IncomeTaxProblemCodes.NoPlaceOfWork);
    }

    [Fact]
    public async Task ATransitTax_DoesNotLowerTheHomeStatesIncomeTax()
    {
        // Lives in California, works in Oregon: California takes what is left after Oregon's income tax alone.
        var oregon = ShippedTaxRules.Read("us-or-2027");
        var california = ShippedTaxRules.Read("us-ca-2027");
        var transit = oregon.Rules.Single(rule => rule.TaxCode == "US-OR-STT");

        oregon.Rules.AddRange(california.Rules);
        oregon.Tables.AddRange(california.Tables);

        async Task<decimal> CaliforniaAsync()
        {
            var request = Request(oregon, transit, 1000m);

            request.PeriodsPerYear = 52;
            request.HomeJurisdictions = ["US", "US-CA"];
            request.RegisteredJurisdictions = ["US-OR", "US-CA"];

            // Oregon's tax on the income alone is higher: leave some of California's by making Oregon's small.
            oregon.Rules.Single(rule => rule.TaxCode == "US-OR-SIT").Enabled = false;

            return (await oregon.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Single(line => line.TaxCode == "US-CA-SIT").Amount;
        }

        var with = await CaliforniaAsync();

        transit.Enabled = false;

        Assert.True(with > 0m);
        Assert.Equal(await CaliforniaAsync(), with);
    }

    [Theory]
    [InlineData("US-MA", "US-MA-SUI")]
    [InlineData("US-RI", "US-RI-TDI")]
    [InlineData("US-OH", "US-OH-SUI")]
    public async Task AStateWhoseFiguresWereNotFound_StopsThePay(string state, string taxCode)
    {
        var rules = ShippedTaxRules.Read("united-states-2027");
        var request = new IncomeTaxRequest
        {
            PayDate = new DateOnly(2027, 6, 15),
            PeriodsPerYear = 26,
            RegisteredJurisdictions = [state],
            HomeJurisdictions = ["US", state],
            WorkJurisdictions = ["US", state],
            UnemploymentJurisdiction = state,
        };

        Assert.Equal(IncomeTaxProblemCodes.NoRuleForJurisdiction, Assert.Single((await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Problems, problem => problem.TaxCode == taxCode).Code);
    }

    // The shipped rules of a state that aren't its income tax or a city's.
    private static IEnumerable<IncomeTaxRule> WageTaxes(string recipe)
        => ShippedTaxRules.Read(recipe).Rules.Where(rule => rule.Category != IncomeTaxCategories.IncomeTax || !string.IsNullOrEmpty(rule.Program));

    private static IncomeTaxRequest Request(ShippedTaxRules rules, IncomeTaxRule rule, decimal pay)
    {
        var state = rule.CollectedBy ?? rule.Jurisdiction;
        var request = new IncomeTaxRequest
        {
            PayDate = rule.EffectiveFrom.AddDays(40),
            PeriodsPerYear = 26,
            Hours = 40m,
            RegisteredJurisdictions = [state],
            HomeJurisdictions = ["US", state],
            WorkJurisdictions = ["US", state, rule.Jurisdiction],
            UnemploymentJurisdiction = state,
            PayerValues = [.. rules.Rules
                .Where(candidate => candidate.PayerValue is IncomeTaxPayerValueKinds.Rate or IncomeTaxPayerValueKinds.HourlyAmount)
                .Select(candidate => new IncomeTaxPayerValue { TaxCode = candidate.TaxCode, Value = AssignedRate })],
        };

        request.PayerFacts.Employees[state] = 500;

        foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, IncomeTaxCategories.Unemployment })
        {
            request.Income[category] = pay;
        }

        return request;
    }
}
