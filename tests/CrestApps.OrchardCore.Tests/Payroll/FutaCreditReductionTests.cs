using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Form 940's credit reduction, Schedule A and the liability of each quarter, on the worked examples of the 2026
/// instructions of Schedule A and Form 940.
/// </summary>
public sealed class FutaCreditReductionTests
{
    private static readonly PayCode _regular = Regular("reg");
    private static readonly Dictionary<string, PayCode> _codes = new(StringComparer.Ordinal) { ["reg"] = _regular };

    [Fact]
    public void OneEmployeeInACreditReductionState_OwesTheReductionOnTheFirst7000()
    {
        var filing = Prepare([Pay("ana", new DateOnly(2026, 3, 6), 50000, "US-CA")]);

        // 7,000.00 taxable: 42.00 at 0.6%, 105.00 of credit reduction at 1.5%.
        Assert.Equal((7000m, 42m, 105m, 147m), (filing.Boxes["7"], filing.Boxes["8"], filing.Boxes["11"], filing.Boxes["12"]));

        // Line 12 is not more than 500: Part 5 stays empty.
        Assert.Equal((0m, 0m), (filing.Boxes["16a"], filing.Boxes["17"]));
        Assert.Empty(filing.Notes);
    }

    [Fact]
    public void ScheduleAExample1_ThreeEmployeesInAStateWithAReduction()
    {
        var filing = Prepare([.. new[] { "a", "b", "c" }.Select(person => Pay(person, new DateOnly(2026, 5, 1), 20000, "US-CA"))]);

        Assert.Equal((60000m, 39000m, 21000m, 315m), (filing.Boxes["3"], filing.Boxes["5"], filing.Boxes["7"], filing.Boxes["11"]));
    }

    [Fact]
    public void ScheduleAExample2_AMoveToAReductionState_UsesUpTheWageBaseInPayDateOrder()
    {
        // Mary: 4,000 a month, January in a state without a reduction, the rest of the year in one with it.
        var statements = Enumerable.Range(1, 12).Select(month => Pay("mary", new DateOnly(2026, month, 28), 4000, month == 1 ? "US-NV" : "US-CA")).ToList();
        var wages = FutaWages.Of(statements, _codes, null, 7000);

        Assert.Equal((4000m, 3000m), (wages.States["US-NV"], wages.States["US-CA"]));
        Assert.Equal(7000m, wages.Quarter(1));
        Assert.Equal(45m, Prepare(statements).Boxes["11"]);

        // 5,000 in Texas, then 6,000 in California: 2,000 of them are under the wage base, 30.00.
        Assert.Equal(30m, Prepare([Pay("sam", new DateOnly(2026, 2, 6), 5000, "US-TX"), Pay("sam", new DateOnly(2026, 6, 5), 6000, "US-CA")]).Boxes["11"]);
    }

    [Fact]
    public void Line3_IsEveryPayment_CashTipsAndEmployerContributionsIncluded()
    {
        // 5,000.00 of wages and 600.00 of cash tips are taxed; the 401(k) match of 250.00 is a payment exempt from the tax
        // (the instructions of line 3 and line 4, retirement).
        var tips = Regular("tips");
        var match = new PayCode { ItemId = "match", Code = "MATCH", Name = "Match", Class = PayCodeClass.EmployerContribution };

        tips.Class = PayCodeClass.ImputedIncome;
        match.Put(PayrollPayCodeSettingsExtensions.DefaultsFor(match));

        var codes = new Dictionary<string, PayCode>(_codes, StringComparer.Ordinal) { ["tips"] = tips, ["match"] = match };
        var pay = Pay("ana", new DateOnly(2026, 3, 6), 5000, "US-TX", stateWages: 5600);

        pay.Lines.Add(new PayStatementLine { Type = PayLineType.ImputedIncome, PayCodeId = "tips", Amount = 600 });
        pay.Lines.Add(new PayStatementLine { Type = PayLineType.EmployerContribution, PayCodeId = "match", Amount = 250 });

        var boxes = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form940), [pay], codes, 2026).Boxes;

        Assert.Equal((5850m, 250m, 5600m, 33.60m), (boxes["3"], boxes["4"], boxes["7"], boxes["8"]));
        Assert.Equal(FutaWages.Of([pay], codes, null, 7000).Quarter(1), boxes["7"]);
    }

    [Fact]
    public void WagesAStateLeavesOut_DontCount()
    {
        // 5,000.00 of FUTA wages of which 1,000.00 was excluded from state unemployment tax: 4,000.00 on Schedule A.
        var filing = Prepare([Pay("ana", new DateOnly(2026, 3, 6), 5000, "US-CA", stateWages: 4000)]);

        Assert.Equal(60m, filing.Boxes["11"]);
    }

    [Fact]
    public void NoOneInAReductionState_NoReduction_AndAYearWithNoRatesIsNoted()
    {
        var filing = Prepare([Pay("ana", new DateOnly(2026, 3, 6), 50000, "US-TX")]);

        Assert.Equal((0m, 42m), (filing.Boxes["11"], filing.Boxes["12"]));
        Assert.Empty(filing.Notes);

        // The rate of 2026 is for 2026 only.
        var next = Prepare([Pay("ana", new DateOnly(2027, 3, 5), 50000, "US-CA")], 2027);

        Assert.Equal(0m, next.Boxes["11"]);
        Assert.Single(next.Notes, note => note.Contains("no credit reduction rates", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNoStateTaxOnThePay_TheWorkSitesStateCounts_AndThePersonIsNamed()
    {
        var filing = Prepare([Pay("ana", new DateOnly(2026, 3, 6), 50000, null)], workJurisdictions: new Dictionary<string, IReadOnlyList<string>> { ["profile-ana"] = ["US-CA-LA", "US-CA"] });

        Assert.Equal(105m, filing.Boxes["11"]);
        Assert.Single(filing.Notes, note => note.StartsWith("ana", StringComparison.Ordinal) && note.Contains("work site", StringComparison.Ordinal));
    }

    [Fact]
    public void AVoidedStatement_TakesUpNoWageBase()
    {
        var voided = Pay("ana", new DateOnly(2026, 1, 9), 7000, "US-TX");
        var reversal = Pay("ana", new DateOnly(2026, 1, 16), -7000, "US-TX", stateWages: -7000);

        reversal.VoidOf = voided.ItemId;

        Assert.Equal(105m, Prepare([voided, reversal, Pay("ana", new DateOnly(2026, 2, 6), 9000, "US-CA")]).Boxes["11"]);
    }

    [Fact]
    public void OverFiveHundred_TheQuartersAreFilled_WithTheReductionInTheFourth()
    {
        // 20 people paid 7,000 in California in the first quarter, 5 more in the third: 175,000 at 0.6% is 1,050.00 and
        // at 1.5% is 2,625.00.
        var filing = Prepare([
            .. Enumerable.Range(1, 20).Select(index => Pay("p" + index, new DateOnly(2026, 2, 6), 7000, "US-CA")),
            .. Enumerable.Range(21, 5).Select(index => Pay("p" + index, new DateOnly(2026, 8, 7), 7000, "US-CA")),
        ]);

        Assert.Equal((1050m, 2625m, 3675m), (filing.Boxes["8"], filing.Boxes["11"], filing.Boxes["12"]));
        Assert.Equal((840m, 0m, 210m, 2625m, 3675m), (filing.Boxes["16a"], filing.Boxes["16b"], filing.Boxes["16c"], filing.Boxes["16d"], filing.Boxes["17"]));
    }

    [Fact]
    public void TheWorksheetsLine10_IsTypedOnTheDraft_AndCountsInLine12()
    {
        // The instructions' worksheet example: 859.80 on line 10 for 21,000.00 of taxable wages, 126.00 on line 8.
        var statements = new[] { "a", "b", "c" }.Select(person => Pay(person, new DateOnly(2026, 5, 1), 7000, "US-TX")).ToList();
        var filing = Prepare(statements, corrections: [new PayrollFilingCorrection { Box = "10", Amount = 859.80m }]);

        Assert.Equal((126m, 859.80m, 985.80m), (filing.Boxes["8"], filing.Boxes["10"], filing.Boxes["12"]));

        // With line 9, all the wages were excluded from state tax: line 11 stays blank.
        var excluded = Prepare([Pay("ana", new DateOnly(2026, 3, 6), 7000, "US-CA")], corrections: [new PayrollFilingCorrection { Box = "9", Amount = 378m }]);

        Assert.Equal((378m, 0m, 420m), (excluded.Boxes["9"], excluded.Boxes["11"], excluded.Boxes["12"]));
    }

    [Fact]
    public async Task ScheduleA_IsOnTheFiling_AndTheReductionIsOwedForTheFourthQuarter()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services =>
        {
            services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>();
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FutaCreditReductionSchedule>());
            services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaxLiabilityContributor, FutaCreditReductionSchedule>());
        });
        var setup = await PayRunTests.SetUpAsync(harness);

        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form940);

        var (filing, periods, lastYear) = await harness.RunAsync(async services =>
        {
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();
            var store = services.GetRequiredService<PayStatementStore>();
            var number = 0;

            foreach (var statement in new[] { Pay("lee", new DateOnly(2026, 2, 6), 5000, "US-TX", code: setup.BonusCodeId), Pay("lee", new DateOnly(2026, 6, 5), 6000, "US-CA", code: setup.BonusCodeId) })
            {
                statement.Number = (++number).ToString(System.Globalization.CultureInfo.InvariantCulture);
                statement.EmployerId = setup.EmployerId;
                statement.StaffMemberId = setup.StaffMemberId;
                statement.ProfileId = profile.ItemId;
                statement.RunId = setup.RunId;
                statement.Currency = "USD";
                await store.CreateAsync(statement);
            }

            var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(setup.EmployerId);
            var liabilities = services.GetRequiredService<ITaxLiabilityService>();

            return (
                (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, UnitedStatesTaxForms.Form940, 2026, 0, CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name))).Filing,
                await liabilities.ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
                await liabilities.ListAsync(setup.EmployerId, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)));
        });

        var schedule = Assert.Single(filing.Schedules);

        // Texas is marked with no amounts; California has its wages, rate and reduction.
        Assert.Equal(FutaCreditReductionSchedule.ScheduleName, schedule.Name);
        Assert.Equal([("CA", "2000.00 0.015 30.00"), ("TX", "")], schedule.Rows.Select(row => (row.Label, string.Join(' ', row.Amounts).Trim())));
        Assert.Equal("30.00", schedule.Totals[^1]);
        Assert.Equal(30m, filing.Boxes["11"]);

        var fourth = periods.Single(period => period.Group == TaxLiabilityGroups.Unemployment && period.Jurisdiction == "US" && period.PeriodStart == new DateOnly(2026, 10, 1));

        // January 31, 2027 is a Sunday.
        Assert.Equal((30m, new DateOnly(2027, 2, 1)), (fourth.Owed, fourth.DueDate));
        Assert.Empty(lastYear);
    }

    private static PayrollFiling Prepare(IReadOnlyList<PayStatement> statements, int year = 2026, IReadOnlyDictionary<string, IReadOnlyList<string>> workJurisdictions = null, IList<PayrollFilingCorrection> corrections = null)
        => PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form940), statements, _codes, year, workJurisdictions: workJurisdictions, corrections: corrections);

    private static PayStatement Pay(string person, DateOnly payDate, decimal amount, string state, decimal? stateWages = null, string code = "reg")
        => new()
        {
            ItemId = $"{person}{payDate:yyyyMMdd}".PadRight(26, '0')[..26],
            StaffMemberId = person,
            ProfileId = "profile-" + person,
            PeriodStart = payDate.AddDays(-13),
            PeriodEnd = payDate,
            PayDate = payDate,
            Status = PayStatementStatus.Paid,
            Gross = amount,
            Snapshot = new PayStatementSnapshot { EmployeeName = person },
            Lines =
            [
                new PayStatementLine { Type = PayLineType.Earning, PayCodeId = code, Amount = amount },
                .. state is null ? Array.Empty<PayStatementLine>() : [new PayStatementLine { Type = PayLineType.Tax, TaxCode = state + "-SUI", TaxCategory = IncomeTaxCategories.Unemployment, Jurisdiction = state, Payer = PayLinePayer.Employer, TaxableWages = stateWages ?? amount, Amount = 0 }],
            ],
        };

    private static PayCode Regular(string id)
    {
        var code = new PayCode { ItemId = id, Code = "REG", Name = "Regular", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular };

        code.Put(PayrollPayCodeSettingsExtensions.DefaultsFor(code));

        return code;
    }
}
