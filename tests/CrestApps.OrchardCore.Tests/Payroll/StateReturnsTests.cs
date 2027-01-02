using System.Text.Json;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Taxation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The states' payroll returns the state recipes add: every formula works, a year's quarters add up to its yearly
/// return, and each kind of return shows what its lines say.
/// </summary>
public sealed class StateReturnsTests
{
    private const int Year = 2026;

    public static TheoryData<string> Recipes => [.. PayrollTaxFormRecipes.StateRecipes()];

    // The yearly return of a state and its quarterly one, with the line of the tax withheld on each.
    public static TheoryData<string, string, string, string, string> YearlyReturns => new()
    {
        { "az", "US-AZ-A1QRT", "3.1", "US-AZ-A1R", "10" },
        { "ct", "US-CT-CT941", "3", "US-CT-CTW3", "1" },
        { "dc", "US-DC-FR900Q", "1", "US-DC-FR900A", "1" },
        { "la", "US-LA-L1", "B", "US-LA-L3", "Total.tax" },
        { "mn", "US-MN-Quarter", "3", "US-MN-Year", "3" },
        { "pa", "US-PA-W3", "WithholdingTax", "US-PA-REV1667", "Total.tax" },
        { "va", "US-VA-VA16", "1", "US-VA-VA6", "14" },
        { "co", "US-CO-DR1094", "1", "US-CO-DR1093", "1" },
        { "ri", "US-RI-941", "1", "US-RI-W3", "6" },
        { "ne", "US-NE-941N", "2", "US-NE-W3N", "7" },
        { "wv", "US-WV-IT101Q", "7", "US-WV-IT103", "A" },
        { "oh", "US-OH-IT501", "WHTotalTax", "US-OH-IT941", "Withheld" },
    };

    [Theory]
    [MemberData(nameof(Recipes))]
    public void EveryReturn_WorksOut_AndHasTheStatesJurisdiction(string recipe)
    {
        var state = "US-" + recipe["payroll-tax-forms-us-".Length..][..2].ToUpperInvariant();

        Assert.All(Forms(recipe), form =>
        {
            Assert.StartsWith(state + "-", form.Name, StringComparison.Ordinal);
            Assert.Equal(state, form.Jurisdiction);
            Assert.Equal(state, form.GetPayrollSettings().PeopleJurisdiction);
            Assert.NotEmpty(form.Fields);
            Assert.StartsWith("Due: ", form.FilingInstructions, StringComparison.Ordinal);

            // A line without a formula is one a person types.
            Assert.All(form.Fields, field => Assert.True(field.CanBeCorrected || !string.IsNullOrEmpty(field.Formula), field.Label));

            var formulas = TaxFormFormulas.Compile(form, PayrollTaxFormRecipes.PayrollFunctions(), new PassThroughStringLocalizer<TaxForm>(), out var errors);

            Assert.True(formulas is not null, form.Name + ": " + string.Join(" ", errors.Select(error => error.Message)));
        });
    }

    [Theory]
    [MemberData(nameof(YearlyReturns))]
    public void TheQuartersOfAYear_AddUpToTheYearlyReturn(string state, string quarterly, string quarterlyLine, string yearly, string yearlyLine)
    {
        var recipe = $"payroll-tax-forms-us-{state}.recipe.json";
        var tax = $"US-{state.ToUpperInvariant()}-SIT";
        var statements = Statements(Enumerable.Range(1, 12).Select(month => (month, Line(tax, 100 + month, 4000))));
        var quarters = Enumerable.Range(1, 4).Sum(quarter => Prepare(recipe, quarterly, statements, quarter).Boxes[quarterlyLine]);

        Assert.Equal(1278, quarters);
        Assert.Equal(quarters, Prepare(recipe, yearly, statements).Boxes[yearlyLine]);
    }

    [Fact]
    public void NewYork_ReportsThePeopleTheContributionsAndTheTaxOfTheCities()
    {
        // Lee is paid every month and Sam in the first month only; the wage base leaves 17,600 of Lee's 24,000 taxable.
        var statements = Statements(
        [
            (1, Line("US-NY-SUI", 700, 10000, 10000)), (2, Line("US-NY-SUI", 532, 7600, 10000)), (3, Line("US-NY-SUI", 0, 0, 4000)),
            (1, Line("US-NY-SIT", 500, 10000)), (2, Line("US-NY-SIT", 510, 10000)), (3, Line("US-NY-NYC-RIT", 120, 4000)), (3, Line("US-NY-YON-NET", 8, 4000)),
        ]).Concat(Statements([(1, Line("US-NY-SUI", 70, 1000, 1000))], "sam")).ToList();

        // The state gave the employer 7%.
        var boxes = Prepare("payroll-tax-forms-us-ny.recipe.json", "US-NY-NYS45", statements, 1, Employer("US-NY-SUI", 7m)).Boxes;

        Assert.Equal((2m, 1m, 1m), (boxes["a"], boxes["b"], boxes["c"]));
        Assert.Equal((25000m, 6400m, 18600m), (boxes["1"], boxes["2"], boxes["3"]));

        // 18,600 at 7%, and 0.075% for the re-employment service fund.
        Assert.Equal((1302m, 13.95m, 1315.95m), (boxes["4"], boxes["5"], boxes["10"]));
        Assert.Equal((1010m, 120m, 8m, 1138m), (boxes["23h"], boxes["23i"], boxes["23j"], boxes["24"]));
        Assert.Equal(2453.95m, boxes["22"]);
    }

    [Theory]

    // Below 50,000 of wages in the quarter the rate is at most 5.4%.
    [InlineData(49999, 540, 0)]
    [InlineData(50000, 0, 700)]
    public void Illinois_LimitsTheRateOfAQuarterWithFewWages(decimal wages, decimal limited, decimal full)
    {
        var boxes = Prepare("payroll-tax-forms-us-il.recipe.json", "US-IL-UI340", Statements([(1, Line("US-IL-SUI", 700, 10000, wages))]), 1, Employer("US-IL-SUI", 7m)).Boxes;

        Assert.Equal((limited, full, limited + full), (boxes["5A"], boxes["5B"], boxes["7"]));
    }

    [Fact]
    public void TheLinesAreInTheOrderOfTheForm_AlsoWhenOneIsWorkedOutFromALineBelowIt()
    {
        var boxes = Prepare("payroll-tax-forms-us-il.recipe.json", "US-IL-UI340", Statements([(1, Line("US-IL-SUI", 700, 7000, 9000))]), 1, Employer("US-IL-SUI", 7m)).Boxes;

        // Line 3, the wages above the base, is line 2 less line 4.
        Assert.Equal(["2", "3", "4"], boxes.Keys.Where(box => box is "2" or "3" or "4"));
        Assert.Equal(2000m, boxes["3"]);
    }

    [Fact]
    public void California_AddsTheContributionsAndTheWithholding()
    {
        var statements = Statements(
        [
            (4, Line("US-CA-SUI", 0, 7000, 20000)), (4, Line("US-CA-ETT", 7, 7000, 20000)), (4, Line("US-CA-SDI", 260, 20000)), (4, Line("US-CA-SIT", 900, 20000)),
        ]);
        var employer = Employer("US-CA-SUI", 3.4m);

        employer.TaxValues.Add(new EmployerTaxValue { TaxCode = "US-CA-ETT", Rates = [new DatedRate { EffectiveFrom = new DateOnly(Year, 1, 1), Rate = 0.1m }] });

        var boxes = Prepare("payroll-tax-forms-us-ca.recipe.json", "US-CA-DE9", statements, 2, employer, [new TaxDeposit { Jurisdiction = "US-CA", Amount = 1000, PeriodStart = new DateOnly(Year, 4, 1), PeriodEnd = new DateOnly(Year, 6, 30) }]).Boxes;

        Assert.Equal((20000m, 7000m, 20000m), (boxes["A"], boxes["B"], boxes["C"]));
        Assert.Equal((238m, 7m, 260m, 900m, 1405m), (boxes["D"], boxes["E"], boxes["F"], boxes["G"], boxes["H"]));
        Assert.Equal(405m, boxes["J"]);
    }

    [Fact]
    public void Oregon_RoundsDownTheTransitTaxAndTheAssessment_AndUsesTheHours()
    {
        var statement = Statement("lee", 1);

        statement.Lines.Add(Line("US-OR-TRIMET", 8.24m, 1001));
        statement.Lines.Add(Line("US-OR-WBF-EE", 0.36m, 0));
        statement.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, Hours = 40.75m, Amount = 1001 });

        var boxes = Prepare("payroll-tax-forms-us-or.recipe.json", "US-OR-OQ", [statement], 1, Employer("US-OR-TRIMET", 0.8237m)).Boxes;

        // 1,001 at 0.8237% is 8.2452..., and 40 hours at 0.018 is 0.72.
        Assert.Equal((0.008237m, 8.24m), (boxes["6a"], boxes["7a"]));
        Assert.Equal((40m, 0.72m, 0.72m), (boxes["27"], boxes["29"], boxes["31"]));
        Assert.Equal(8.96m, boxes["32"]);
    }

    [Fact]
    public void ALineTheRecordsCantTell_IsTyped_AndTheTotalFollows()
    {
        var statements = Statements([(1, Line("US-MO-SIT", 1000, 20000))]);
        var corrections = new List<PayrollFilingCorrection> { new() { Box = "2", Amount = 20 } };
        var filing = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form("payroll-tax-forms-us-mo.recipe.json", "US-MO-MO941"), statements, new Dictionary<string, PayCode>(), Year, 1, corrections: corrections);

        Assert.Equal((1000m, 20m, 980m), (filing.Boxes["1"], filing.Boxes["2"], filing.Boxes["7"]));
    }

    [Fact]
    public void AnUnemploymentReturn_SaysTheEmployerHasNoRate_AndLeavesOutPeopleOfOtherStates()
    {
        var statements = Statements([(1, Line("US-FL-SUI", 0, 7000, 9000))]).Concat(Statements([(1, Line("US-GA-SUI", 0, 5000))], "sam")).ToList();
        var filing = Prepare("payroll-tax-forms-us-fl.recipe.json", "US-FL-RT6", statements, 1);

        Assert.Contains(filing.Notes, note => note.Contains("US-FL-SUI", StringComparison.Ordinal));
        Assert.Equal((1m, 9000m, 2000m, 7000m), (filing.Boxes["1.1"], filing.Boxes["2"], filing.Boxes["3"], filing.Boxes["4"]));
    }

    [Fact]
    public void OregonsPrograms_AndNewMexicosFee_ReadTheirOwnDeposits()
    {
        var statement = Statement("lee", 1);

        statement.Lines.Add(Line("US-OR-SIT", 300, 4000));
        statement.Lines.Add(Line("US-OR-STT", 4, 4000));

        // Withholding, each program under its own code, and the city's taxes, which are not on this return.
        TaxDeposit[] deposits =
        [
            new() { Jurisdiction = "US-OR", Amount = 250 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-STT", Amount = 4 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-PFML", Amount = 24 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-TRIMET", Amount = 8 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-LANE", Amount = 7 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-WBF", Amount = 3 },
            new() { Jurisdiction = "US-OR", Agency = "US-OR-PORTLAND", Amount = 40 },
            new() { Jurisdiction = "US-OR", Group = TaxLiabilityGroups.Unemployment, Amount = 90 },
        ];
        var oregon = Prepare("payroll-tax-forms-us-or.recipe.json", "US-OR-OQ", [statement], 1, deposits: deposits).Boxes;

        Assert.Equal((250m, 50m, 4m, 0m), (oregon["3a"], oregon["4a"], oregon["3b"], oregon["4b"]));
        Assert.Equal((8m, 7m, 90m, 24m, 3m), (oregon["8a"], oregon["8b"], oregon["20a"], oregon["20b"], oregon["30"]));

        var worker = Statement("sam", 1);

        worker.Lines.Add(Line("US-NM-WCFEE-EE", 2, 0));

        var newMexico = Prepare("payroll-tax-forms-us-nm.recipe.json", "US-NM-TRD41431", [worker], 1, deposits: [new() { Jurisdiction = "US-NM", Agency = "US-NM-WCFEE", Amount = 4 }, new() { Jurisdiction = "US-NM", Group = TaxLiabilityGroups.Unemployment, Amount = 70 }]).Boxes;

        // One person at 4.80 for the quarter, 4.00 of it paid.
        Assert.Equal((4.80m, 4m, 0.80m), (newMexico["6"], newMexico["7"], newMexico["8"]));
    }

    [Theory]
    [InlineData(2026, 18)]
    [InlineData(2027, 24)]
    public void OregonsHourlyAssessment_IsTheYears(int year, int tax)
    {
        // Box 28 is 1.8 cents an hour in 2026 and 2.4 cents in 2027, both halves of it; box 16b is 1% in both years.
        var statement = Statement("lee", 1);

        statement.PayDate = new DateOnly(year, 1, 31);
        statement.Lines.Add(Line("US-OR-WBF-EE", 9, 0));
        statement.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, Hours = 1000, Amount = 20000 });

        var boxes = Prepare("payroll-tax-forms-us-or.recipe.json", "US-OR-OQ", [statement], 1, year: year).Boxes;

        Assert.Equal((tax / 1000m, tax, 0.01m), (boxes["28"], boxes["29"], boxes["16b"]));
    }

    [Fact]
    public void WhatWasDepositedForEachMonth_GoesOnItsOwnLine()
    {
        var statements = Statements([(1, Line("US-AL-SIT", 100, 4000)), (2, Line("US-AL-SIT", 110, 4000)), (3, Line("US-AL-SIT", 120, 4000))]);

        // Form A-1 asks for the tax remitted for the first two months: the third month's is paid with the form.
        var alabama = Prepare("payroll-tax-forms-us-al.recipe.json", "US-AL-A1", statements, 1, deposits: Deposits("US-AL", (1, 100), (2, 110), (3, 120))).Boxes;

        Assert.Equal((330m, 210m, 120m), (alabama["3"], alabama["4"], alabama["8"]));

        // Form 941N has a line for each of them, and Form W-3N one for each quarter.
        var deposits = Deposits("US-NE", (1, 10), (2, 20), (4, 40), (9, 90), (12, 120));
        var quarter = Prepare("payroll-tax-forms-us-ne.recipe.json", "US-NE-941N", Statements([(1, Line("US-NE-SIT", 50, 4000))]), 1, deposits: [.. deposits.Take(2)]).Boxes;
        var year = Prepare("payroll-tax-forms-us-ne.recipe.json", "US-NE-W3N", Statements([(1, Line("US-NE-SIT", 280, 4000))]), deposits: deposits).Boxes;

        Assert.Equal((10m, 20m, 20m), (quarter["7"], quarter["8"], quarter["9"]));
        Assert.Equal((30m, 40m, 90m, 120m, 280m, 0m), (year["9"], year["10"], year["11"], year["12"], year["13"], year["14"]));

        // Form WH-1606 asks for the fourth quarter's alone, whatever was paid before it.
        var carolina = Prepare("payroll-tax-forms-us-sc.recipe.json", "US-SC-WH1606", Statements([(1, Line("US-SC-SIT", 100, 4000)), (11, Line("US-SC-SIT", 70, 4000))]), deposits: Deposits("US-SC", (1, 90), (11, 50))).Boxes;

        Assert.Equal((70m, 50m, 20m), (carolina["1"], carolina["2"], carolina["4"]));
    }

    [Fact]
    public void EveryDepositARecipeReads_IsOfAnAgencyWithItsOwnCode_OrOfAJurisdictionThatHasTaxesOfItsOwn()
    {
        var agencies = ShippedTaxAgencies.List(ShippedTaxAgencies.UnitedStates);
        var codes = agencies.Where(agency => agency.Code is not null).Select(agency => agency.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var read = PayrollTaxFormRecipes.StateRecipes()
            .SelectMany(Forms)
            .SelectMany(form => form.Fields)
            .SelectMany(field => System.Text.RegularExpressions.Regex.Matches(field.Formula ?? string.Empty, @"DEPOSITS\('([^']+)'").Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(read);
        Assert.All(read, name => Assert.True(name.Length == "US-XX".Length || codes.Contains(name), name));
    }

    [Theory]
    [InlineData("us-hi", "US-HI-HW14", 1, 15)]
    [InlineData("us-nj", "US-NJ-NJW3M", 2, 15)]
    [InlineData("us-nm", "US-NM-TRD41431", 1, 25)]
    [InlineData("us-ok", "US-OK-Quarter", 1, 20)]
    [InlineData("us-vt", "US-VT-WHT436", 1, 25)]
    [InlineData("us-vt", "US-VT-WHT434", 1, null)]
    [InlineData("us-ny", "US-NY-NYS45", 1, null)]
    public void AReturn_IsDueWhenItsDocumentSays(string state, string name, int months, int? day)
    {
        var filing = new PayrollTaxFormFiling(PayrollTaxFormRecipes.Form($"payroll-tax-forms-{state}.recipe.json", name), PayrollTaxFormRecipes.Functions(), new PassThroughStringLocalizer<TaxForm>());

        Assert.Equal((months, day), (filing.DueMonths, filing.DueDay));
    }

    [Fact]
    public async Task ACorrection_IsInTheMonthOfThePayItCorrects()
    {
        // January's 2,000 went out with 40 withheld of 100: a pay of March records the other 60 and nothing more of wages.
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());
        var setup = await PayRunTests.SetUpAsync(harness);
        var january = Statement("statement0000000000000000a", 1);
        var march = Statement("statement0000000000000000b", 3);
        var correction = Line("US-AZ-SIT", 60, 500);

        january.Lines.Add(Line("US-AZ-SIT", 40, 1500));
        march.Lines.Add(Line("US-AZ-SIT", 110, 2100));
        correction.CorrectsStatementId = january.ItemId;
        correction.CorrectsPayDate = january.PayDate;
        march.Lines.Add(correction);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<PayStatementStore>();

            foreach (var statement in new[] { january, march })
            {
                statement.EmployerId = setup.EmployerId;
                statement.Status = PayStatementStatus.Paid;
                await store.CreateAsync(statement);
            }
        });

        var statements = await harness.RunAsync(services => services.GetRequiredService<PayStatementStore>().ListByTaxDayAsync(setup.EmployerId, new DateOnly(Year, 1, 1), new DateOnly(Year, 12, 31)), commit: false);

        Assert.Equal(2, statements.Count);

        var quarter = Prepare("payroll-tax-forms-us-az.recipe.json", "US-AZ-A1QRT", statements, 1).Boxes;

        // MONTHTAX of the quarter's three months, and below MONTHTAXABLE of the year on Ohio's form.
        Assert.Equal((100m, 0m, 110m, 210m), (quarter["B1"], quarter["B2"], quarter["B3"], quarter["B4"]));
        Assert.Equal(4100m, quarter["E"]);

        foreach (var line in statements.SelectMany(statement => statement.Lines))
        {
            line.TaxCode = "US-OH-SIT";
            line.Jurisdiction = "US-OH";
        }

        var year = Prepare("payroll-tax-forms-us-oh.recipe.json", "US-OH-IT941", statements).Boxes;

        Assert.Equal((100m, 110m), (year["Withheld.1"], year["Withheld.3"]));
        Assert.Equal((2000m, 2100m), (year["Payroll.1"], year["Payroll.3"]));
    }

    [Fact]
    public void AVoidedStatement_IsNotCounted()
    {
        var statement = Statement("lee", 1);
        var reversal = Statement("lee", 1);

        statement.Lines.Add(Line("US-AL-SIT", 100, 2000));
        reversal.ItemId = "reversal";
        reversal.VoidOf = statement.ItemId;
        reversal.Gross = -reversal.Gross;
        reversal.Lines.Add(Line("US-AL-SIT", -100, -2000));

        var boxes = Prepare("payroll-tax-forms-us-al.recipe.json", "US-AL-A1", [statement, reversal], 1).Boxes;

        Assert.Equal((0m, 0m), (boxes["2"], boxes["3"]));
    }

    private static IEnumerable<TaxForm> Forms(string recipe)
        => PayrollTaxFormRecipes.Forms(recipe).Select(form => form.Deserialize<TaxForm>(CatalogDeploymentSerializer.Options));

    private static PayrollFiling Prepare(string recipe, string name, IReadOnlyList<PayStatement> statements, int quarter = 0, Employer employer = null, IReadOnlyList<TaxDeposit> deposits = null, int year = Year)
    {
        // A filing holds what was paid in its period.
        var paid = statements.Where(statement => quarter == 0 || ((statement.PayDate.Month - 1) / 3) + 1 == quarter).ToList();

        return PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(recipe, name), paid, new Dictionary<string, PayCode>(), year, quarter, employer, deposits: deposits, rules: Rules(recipe["payroll-tax-forms-".Length..][..5], year, quarter));
    }

    // The state's rules on the last day of the period, as its recipe ships them.
    private static List<IncomeTaxRule> Rules(string state, int year, int quarter)
    {
        var to = new DateOnly(year, quarter == 0 ? 12 : quarter * 3, 1).AddMonths(1).AddDays(-1);

        return [.. ShippedTaxRules.Read(ShippedTaxRules.Names().Where(name => name == $"{state}-{year}").ToArray()).Rules.Where(rule => rule.EffectiveFrom <= to && (rule.EffectiveTo is null || rule.EffectiveTo >= to))];
    }

    private static List<TaxDeposit> Deposits(string jurisdiction, params (int Month, decimal Amount)[] deposits)
        => [.. deposits.Select(deposit => new TaxDeposit
        {
            Jurisdiction = jurisdiction,
            Amount = deposit.Amount,
            PeriodStart = new DateOnly(Year, deposit.Month, 1),
            PeriodEnd = new DateOnly(Year, deposit.Month, 1).AddMonths(1).AddDays(-1),
        })];

    private static Employer Employer(string taxCode, decimal rate)
        => new() { ItemId = "employer", Name = "Contoso", TaxValues = [new EmployerTaxValue { TaxCode = taxCode, Rates = [new DatedRate { EffectiveFrom = new DateOnly(Year, 1, 1), Rate = rate }] }] };

    private static List<PayStatement> Statements(IEnumerable<(int Month, PayStatementLine Line)> lines, string person = "lee")
        => [.. lines.GroupBy(pair => pair.Month).Select(month =>
        {
            var statement = Statement(person, month.Key);

            foreach (var (_, line) in month)
            {
                statement.Lines.Add(line);
            }

            return statement;
        })];

    private static PayStatement Statement(string person, int month)
        => new()
        {
            ItemId = $"{person}-{month}",
            StaffMemberId = person,
            ProfileId = person,
            Gross = 4000,
            PeriodStart = new DateOnly(Year, month, 1),
            PeriodEnd = new DateOnly(Year, month, 1).AddMonths(1).AddDays(-1),
            PayDate = new DateOnly(Year, month, 1).AddMonths(1).AddDays(-1),
        };

    private static PayStatementLine Line(string code, decimal amount, decimal taxable, decimal? subject = null)
        => new() { Type = PayLineType.Tax, TaxCode = code, Jurisdiction = code[..code.LastIndexOf('-')], Amount = amount, TaxableWages = taxable, SubjectWages = subject };
}
