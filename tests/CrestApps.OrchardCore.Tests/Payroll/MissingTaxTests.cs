using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Handlers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Pay that went out without its taxes: Lee was paid 2,000 for two weeks on 2027-01-01 with no tax, because the 2027
/// rules weren't on the site yet. With them (single, nothing else on the W-4) the pay owes 153.54 of income tax, 124.00
/// of Social Security and 29.00 of Medicare, and the employer 124.00, 29.00 and 12.00 of federal unemployment tax.
/// </summary>
public sealed class MissingTaxTests
{
    private const string FirstStatementId = "statementwithouttaxes00001";

    private static readonly DateOnly _firstPayDate = new(2027, 1, 1);
    private static readonly DateOnly _nextPayDate = new(2027, 1, 15);
    private static readonly DateOnly _yearEnd = new(2027, 12, 31);
    private static readonly System.Security.Claims.ClaimsPrincipal _clerk = CalendarTestHarness.User("clerk", PayrollPermissions.ManagePayrollFilings.Name, PayrollPermissions.PreparePayRuns.Name);

    [Fact]
    public async Task PayWithoutTaxes_IsFound_AndAnAdjustmentInTheNextRunMakesTheReturnRight()
    {
        await using var site = await Site.CreateAsync();
        var check = Assert.Single(await site.FindAsync());

        Assert.Equal((FirstStatementId, _firstPayDate, true), (check.StatementId, check.PayDate, check.IsOpen));
        Assert.Empty(check.Problems);
        Assert.Equal(
            [("US-FIT", 153.54m), ("US-MED-EE", 29.00m), ("US-SS-EE", 124.00m)],
            check.Taxes.Where(tax => tax.Payer == PayLinePayer.Employee).Select(tax => (tax.TaxCode, tax.Missing)).Order());
        Assert.Equal(
            [("US-FUTA", 12.00m), ("US-MED-ER", 29.00m), ("US-SS-ER", 124.00m)],
            check.Taxes.Where(tax => tax.Payer == PayLinePayer.Employer).Select(tax => (tax.TaxCode, tax.Missing)).Order());

        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);
        var planned = await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId });

        Assert.True(planned.Succeeded, string.Join(" ", planned.Errors));
        Assert.False(Assert.Single(await site.FindAsync()).IsOpen);

        // The same pay again: nothing is left to plan.
        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId })).Succeeded);

        var statement = await site.PayAsync(runId);

        // Its own 306.54 and the 306.54 of the first pay.
        Assert.Equal(2000m - (2 * 306.54m), statement.Net);
        Assert.Equal(6, statement.Lines.Count(line => line.CorrectsStatementId == FirstStatementId && line.CorrectsPayDate == _firstPayDate));
        Assert.Empty(await site.FindAsync());

        var (filing, liabilities) = await site.Harness.RunAsync(async services => (
            (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(await site.EmployerAsync(services), UnitedStatesTaxForms.Form941, 2027, 1, _clerk)).Filing,
            await services.GetRequiredService<ITaxLiabilityService>().ListAsync(site.Setup.EmployerId, _firstPayDate, _yearEnd)));

        // Both pays: 307.08 of income tax, 4,000 of Social Security wages at 12.4% and of Medicare wages at 2.9%.
        Assert.Equal((307.08m, 4000m, 496m, 4000m, 116m), (filing.Boxes["3"], filing.Boxes["5a"], filing.Boxes["5a.tax"], filing.Boxes["5c"], filing.Boxes["5c.tax"]));
        Assert.Equal((919.08m, 24m), (
            liabilities.Where(period => period.Group == TaxLiabilityGroups.Withholding).Sum(period => period.Owed),
            liabilities.Where(period => period.Group == TaxLiabilityGroups.Unemployment).Sum(period => period.Owed)));
    }

    [Fact]
    public async Task ACorrectionCountsInTheDepositPeriodOfTheFirstPay_AndVoidingItMakesTheTaxesMissingAgain()
    {
        await using var site = await Site.CreateAsync(employer => employer.Registrations[0].DepositFrequency = DepositSchedules.SemiWeekly);
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId })).Succeeded);

        var statement = await site.PayAsync(runId);
        var periods = await site.Harness.RunAsync(async services => (await services.GetRequiredService<ITaxLiabilityService>().ListAsync(site.Setup.EmployerId, _firstPayDate, _yearEnd))
            .Where(period => period.Group == TaxLiabilityGroups.Withholding)
            .ToList());

        // 153.54 + 2 × 124.00 + 2 × 29.00 in the period of each pay date.
        Assert.Equal(2, periods.Count);
        Assert.All(periods, period => Assert.Equal(459.54m, period.Owed));

        var voided = await site.Harness.RunAsync(async services => await services.GetRequiredService<IPayRunService>().VoidStatementAsync(
            await services.GetRequiredService<PayStatementStore>().FindByIdAsync(statement.ItemId), _clerk, "Paid twice"));

        Assert.True(voided.Succeeded, string.Join(" ", voided.Errors));
        Assert.Equal(306.54m, Assert.Single(await site.FindAsync()).EmployeeMissing);
    }

    [Fact]
    public async Task AnAdjustmentLargerThanNetPay_TakesWhatIsThere_AndTheRestStaysForALaterPay()
    {
        await using var site = await Site.CreateAsync();
        var small = await site.OpenRunAsync(_nextPayDate, hours: 10);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = small })).Succeeded);

        var first = await site.PayAsync(small);
        var left = Assert.Single(await site.FindAsync());

        // 200 of pay less its own 12.40 and 2.90: 184.70 is taken of the 306.54, and 121.84 is left.
        Assert.Equal((0m, 121.84m, 0m), (first.Net, left.EmployeeMissing, left.EmployerMissing));
        Assert.True(left.IsOpen);
        Assert.NotEmpty(first.Warnings);

        var next = await site.OpenRunAsync(new DateOnly(2027, 1, 29), hours: 100);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = next })).Succeeded);

        var second = await site.PayAsync(next);

        Assert.Equal(2000m - 306.54m - 121.84m, second.Net);
        Assert.Empty(await site.FindAsync());
    }

    [Fact]
    public async Task TheShareCanBeTakenOverSeveralPays_OrPaidByTheEmployer_WithoutChangingNetPay()
    {
        await using var site = await Site.CreateAsync();
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId, Pays = 2 })).Succeeded);

        var half = await site.PayAsync(runId);

        // Half of each of 153.54, 124.00 and 29.00.
        Assert.Equal(2000m - 306.54m - 153.27m, half.Net);
        Assert.Equal((153.27m, 0m), (Assert.Single(await site.FindAsync()).EmployeeMissing, Assert.Single(await site.FindAsync()).EmployerMissing));

        // A run of its own pays nothing and records the other half; the employer pays it.
        var corrected = await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], Choice = PayTaxChoice.CorrectionRun });

        Assert.True(corrected.Succeeded, string.Join(" ", corrected.Errors));

        var statement = await site.PayAsync(corrected.Run.ItemId);

        Assert.Equal((0m, 0m), (statement.Gross, statement.Net));
        Assert.Equal(153.27m, statement.Lines.Where(line => line.Type == PayLineType.Tax).Sum(line => line.Amount));
        Assert.Equal(153.27m, statement.Lines.Where(line => line.Type == PayLineType.Reimbursement).Sum(line => line.Amount));
        Assert.Empty(await site.FindAsync());
    }

    [Fact]
    public async Task TheWageBase_CountsTheFirstPay_InTheRunThatCorrectsIt()
    {
        var wageBase = ShippedTaxRules.Read("united-states-2027").Rules.Single(rule => rule.TaxCode == "US-SS-EE").WageBase.Value;

        await using var site = await Site.CreateAsync(gross: wageBase - 500);
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId, Choice = PayTaxChoice.EmployerPays })).Succeeded);

        var statement = await site.PayAsync(runId);

        Assert.Equal(500m, statement.Lines.Single(line => line.TaxCode == "US-SS-EE" && line.CorrectsStatementId is null).TaxableWages);
        Assert.DoesNotContain(statement.Lines, line => line.TaxCode == "US-FUTA" && line.CorrectsStatementId is null && line.Amount != 0);
        Assert.Empty(await site.FindAsync());
    }

    [Fact]
    public async Task InTheNextYear_IncomeTaxIsNoLongerOffered_AndTheOtherTaxesAre()
    {
        await using var site = await Site.CreateAsync();

        site.Today = new DateOnly(2028, 1, 3);

        var check = Assert.Single(await site.FindAsync());

        Assert.Equal(["US-FIT"], check.Taxes.Where(tax => !tax.CanCorrect).Select(tax => tax.TaxCode));
        Assert.True(check.IsOpen);

        var runId = await site.OpenRunAsync(new DateOnly(2028, 1, 14), hours: 100);

        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId })).Succeeded);

        var codes = await site.Harness.RunAsync(async services => (await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(runId))
            .Where(input => input.TaxAdjustment is not null)
            .Select(input => input.TaxAdjustment.TaxCode)
            .Order()
            .ToList());

        Assert.Equal(["US-FUTA", "US-MED-EE", "US-MED-ER", "US-SS-EE", "US-SS-ER"], codes);
    }

    [Fact]
    public async Task ARunThatIsPaidBefore_OfAnotherPerson_OrInAClosedYear_CannotCorrectIt()
    {
        await using var site = await Site.CreateAsync();
        var before = await site.OpenRunAsync(new DateOnly(2026, 12, 31), hours: 100);
        var others = await site.OpenRunAsync(_nextPayDate, hours: null, staffMemberIds: ["somebodyelse00000000000001"]);
        var next = await site.OpenRunAsync(_nextPayDate, hours: 100);

        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = before })).Succeeded);
        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = others })).Succeeded);
        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = [], RunId = next })).Succeeded);

        await site.Harness.RunAsync(async services =>
        {
            var employer = await site.EmployerAsync(services);

            employer.ClosedYears.Add(2027);
            await services.GetRequiredService<IEmployerManager>().UpdateAsync(employer);
        });

        var closed = await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = next });

        Assert.Contains("2027", Assert.Single(closed.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARuleChangedForAPastPayDate_OpensTheCheck_WithTheReason_AndTheDecisionIsKept()
    {
        await using var site = await Site.CreateAsync();
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId });
        await site.PayAsync(runId);
        site.Today = new DateOnly(2027, 2, 10);

        // The return of the quarter was filed already.
        await site.Harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingService>();
            var filing = (await filings.PrepareAsync(await site.EmployerAsync(services), UnitedStatesTaxForms.Form941, 2027, 1, _clerk)).Filing;

            Assert.True((await filings.MarkFiledAsync(filing, new DateOnly(2027, 2, 1), "CONF-1", _clerk)).Succeeded);
        });

        // The rules of 2027 came after the pay, so they opened a check, which the correction closed.
        var opened = Assert.Single(await site.ReviewsAsync(openOnly: false));

        Assert.Contains(opened.Causes, cause => cause.TaxCode == "US-SS-EE" && cause.Added);
        Assert.NotNull(opened.ClosedUtc);

        // A rule for later pay asks nothing; one in effect since last month does.
        await site.ChangeRuleAsync(rule => rule.EffectiveFrom = new DateOnly(2027, 3, 1));
        Assert.Empty(await site.ReviewsAsync(openOnly: true));

        await site.ChangeRuleAsync(rule =>
        {
            rule.EffectiveFrom = _firstPayDate;
            rule.Rate = 6.3m;
        });

        var review = Assert.Single(await site.ReviewsAsync(openOnly: true));
        var cause = Assert.Single(review.Causes);

        Assert.Equal(("US-SS-EE", _firstPayDate, false), (cause.TaxCode, cause.EffectiveFrom, cause.Added));
        Assert.Equal((_firstPayDate, site.Today), (review.From, review.To));

        // 0.1% of each 2,000.
        var checks = await site.FindAsync();

        Assert.Equal([(_firstPayDate, 2m), (_nextPayDate, 2m)], checks.Select(check => (check.PayDate, check.EmployeeMissing)));
        Assert.All(checks, check => Assert.Equal(UnitedStatesTaxForms.Form941, Assert.Single(check.FiledReturns).Form));

        var ids = checks.Select(check => check.StatementId).ToList();

        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = ids, Choice = PayTaxChoice.Leave })).Succeeded);
        Assert.True((await site.DecideAsync(new PayTaxCorrection { StatementIds = ids, Choice = PayTaxChoice.Leave, Note = "Two dollars each" })).Succeeded);

        var decision = Assert.Single(Assert.Single(await site.ReviewsAsync(openOnly: false), closed => closed.ItemId == review.ItemId).Decisions);

        Assert.Equal((PayTaxChoice.Leave, "Two dollars each", "clerk"), (decision.Choice, decision.Note, decision.By));
        Assert.Empty(await site.ReviewsAsync(openOnly: true));
        Assert.All(await site.FindAsync(), check => Assert.False(check.IsOpen));

        // The rule changes once more: it is asked again.
        await site.ChangeRuleAsync(rule => rule.Rate = 6.4m);

        Assert.Single(await site.ReviewsAsync(openOnly: true));
        Assert.All(await site.FindAsync(), check => Assert.True(check.IsOpen));
    }

    [Fact]
    public async Task ARuleChangedBeforeAFinalPaysDate_OpensTheCheckToThatDay()
    {
        await using var site = await Site.CreateAsync();

        // The run was processed ahead of its pay date.
        await site.Harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<PayStatementStore>();
            var statement = await store.FindByIdAsync(FirstStatementId);

            statement.PayDate = _nextPayDate;
            await store.UpdateAsync(statement);
        });
        await site.ChangeRuleAsync(rule =>
        {
            rule.EffectiveFrom = _nextPayDate;
            rule.Rate = 6.3m;
        });

        var review = Assert.Single(await site.ReviewsAsync(openOnly: true));

        Assert.Equal(_nextPayDate, review.To);
        Assert.Contains(review.Causes, cause => cause.EffectiveFrom == _nextPayDate);
    }

    [Fact]
    public async Task ARunAlreadyCalculated_IsCalculatedAgainWithTheAdjustment()
    {
        await using var site = await Site.CreateAsync();
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        await site.CalculateAsync(runId);

        var planned = await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId });

        Assert.True(planned.Succeeded, string.Join(" ", planned.Errors));

        var statement = await site.Harness.RunAsync(async services => Assert.Single(await services.GetRequiredService<IPayRunService>().ListStatementsAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId))), commit: false);

        Assert.Equal(2000m - (2 * 306.54m), statement.Net);
        Assert.Equal(6, statement.Lines.Count(line => line.CorrectsStatementId == FirstStatementId));
    }

    [Fact]
    public async Task NobodyDecidesAboutTheTaxesOfTheirOwnPay()
    {
        await using var site = await Site.CreateAsync();
        var runId = await site.OpenRunAsync(_nextPayDate, hours: 100);

        // The clerk is Lee.
        await site.Harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<CrestApps.OrchardCore.Staff.Services.IStaffMemberManager>();
            var lee = await staff.FindByIdAsync(site.Setup.StaffMemberId);

            lee.UserId = "clerk";
            await staff.UpdateAsync(lee);
        });

        var decided = await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], RunId = runId });

        Assert.Contains("your own pay", Assert.Single(decided.Errors), StringComparison.Ordinal);
        Assert.True(Assert.Single(await site.FindAsync()).IsOpen);
        Assert.False((await site.DecideAsync(new PayTaxCorrection { StatementIds = [FirstStatementId], Choice = PayTaxChoice.Leave, Note = "Mine" })).Succeeded);
    }

    // Lee's first pay of 2027 with no tax, and then the shipped rules of 2027.
    private sealed class Site : IAsyncDisposable
    {
        private int _ticks;

        public CalendarTestHarness Harness { get; private set; }

        public PayRunTests.Setup Setup { get; private set; }

        public DateOnly Today { get; set; } = new(2027, 1, 10);

        public static async Task<Site> CreateAsync(Action<Employer> employerSetup = null, decimal gross = 2000)
        {
            var site = new Site();
            var clock = new Mock<IClock>();

            // Time passes, so what was decided last is known.
            clock.Setup(candidate => candidate.UtcNow).Returns(() => site.Today.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc).AddSeconds(site._ticks++));

            site.Harness = await PayRunTests.CreateHarnessAsync(services =>
            {
                services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>();
                services.AddElectionFieldSet(CrestApps.OrchardCore.Tests.Taxation.ShippedTaxRules.Certificate("US"));
                services.AddIncomeTaxWithholdingMethod<UnitedStatesFormW4WithholdingMethod>();
                services.AddSingleton(clock.Object);
                services.AddSingleton(Mock.Of<global::OrchardCore.DisplayManagement.Notify.INotifier>());
                services.AddSingleton(Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>());
                services.AddSingleton<Microsoft.AspNetCore.Mvc.Localization.IHtmlLocalizer<IncomeTaxRuleChangeObserver>>(new Telephony.Doubles.PassThroughHtmlLocalizer<IncomeTaxRuleChangeObserver>());
                services.AddScoped(serviceProvider => new Lazy<IEnumerable<IIncomeTaxRuleObserver>>(serviceProvider.GetServices<IIncomeTaxRuleObserver>));
                services.AddScoped<ICatalogEntryHandler<IncomeTaxRule>, IncomeTaxRuleObserversHandler>();
                services.AddScoped<IIncomeTaxRuleObserver, IncomeTaxRuleChangeObserver>();
                services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => site.Today.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), TimeSpan.Zero));
            });

            await PayrollTaxFormRecipes.SeedAsync(site.Harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941);
            site.Setup = await PayRunTests.SetUpAsync(site.Harness, employerSetup: employerSetup);

            await site.Harness.RunAsync(async services =>
            {
                var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([site.Setup.EmployerId])).Single();
                var regular = await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG");

                await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
                {
                    ItemId = FirstStatementId,
                    Number = "1",
                    EmployerId = site.Setup.EmployerId,
                    StaffMemberId = site.Setup.StaffMemberId,
                    ProfileId = profile.ItemId,
                    PeriodStart = new DateOnly(2026, 12, 13),
                    PeriodEnd = new DateOnly(2026, 12, 26),
                    PayDate = _firstPayDate,
                    Status = PayStatementStatus.Paid,
                    Currency = "USD",
                    Gross = gross,
                    Net = gross,
                    Snapshot = new PayStatementSnapshot { EmployeeName = "Lee Park" },
                    Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = regular.ItemId, Amount = gross }],
                });

                var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
                var tables = services.GetRequiredService<INamedCatalog<TaxTable>>();
                var shipped = ShippedTaxRules.Read("united-states-2027");

                foreach (var rule in await rules.ListAsync())
                {
                    await rules.DeleteAsync(rule);
                }

                foreach (var table in shipped.Tables)
                {
                    await tables.CreateAsync(table);
                }

                foreach (var rule in shipped.Rules)
                {
                    await rules.CreateAsync(rule);
                }
            });

            return site;
        }

        public Task<IReadOnlyList<PayTaxCheck>> FindAsync()
            => Harness.RunAsync(async services => await services.GetRequiredService<IMissingTaxService>().FindAsync(await EmployerAsync(services), _firstPayDate, _yearEnd), commit: false);

        public Task<PayRunResult> DecideAsync(PayTaxCorrection correction)
            => Harness.RunAsync(async services => await services.GetRequiredService<IMissingTaxService>().DecideAsync(await EmployerAsync(services), correction, _clerk));

        public Task<IReadOnlyList<PayTaxReview>> ReviewsAsync(bool openOnly)
            => Harness.RunAsync(services => services.GetRequiredService<IMissingTaxService>().ListReviewsAsync([Setup.EmployerId], openOnly), commit: false);

        // Changes the employee's Social Security rule.
        public Task ChangeRuleAsync(Action<IncomeTaxRule> change)
            => Harness.RunAsync(async services =>
            {
                var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
                var rule = (await rules.ListAsync()).Single(candidate => candidate.TaxCode == "US-SS-EE");

                change(rule);
                await rules.UpdateAsync(rule);
            });

        public async Task<Employer> EmployerAsync(IServiceProvider services)
            => await services.GetRequiredService<IEmployerManager>().FindByIdAsync(Setup.EmployerId);

        public Task<string> OpenRunAsync(DateOnly payDate, decimal? hours, IList<string> staffMemberIds = null)
            => Harness.RunAsync(async services =>
            {
                var runs = services.GetRequiredService<IPayRunManager>();
                var run = await runs.NewAsync();

                run.EmployerId = Setup.EmployerId;
                run.PayScheduleId = (await services.GetRequiredService<IPayScheduleManager>().GetAllAsync()).Single().ItemId;
                run.PeriodEnd = payDate.AddDays(-6);
                run.PeriodStart = run.PeriodEnd.AddDays(-13);
                run.PayDate = payDate;
                run.StaffMemberIds = staffMemberIds ?? [];
                await runs.CreateAsync(run);

                if (hours is not null)
                {
                    var inputs = services.GetRequiredService<IPayRunInputManager>();
                    var input = await inputs.NewAsync();

                    input.RunId = run.ItemId;
                    input.StaffMemberId = Setup.StaffMemberId;
                    input.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG")).ItemId;
                    input.Hours = hours;
                    await inputs.CreateAsync(input);
                }

                return run.ItemId;
            });

        public Task CalculateAsync(string runId)
            => Harness.RunAsync(async services =>
            {
                var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId);
                var result = await services.GetRequiredService<IPayRunService>().CalculateAsync(run, _clerk);

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            });

        // Calculates a run and makes its statement final, as processing it does.
        public async Task<PayStatement> PayAsync(string runId)
        {
            await CalculateAsync(runId);

            return await Harness.RunAsync(async services =>
            {
                var runs = services.GetRequiredService<IPayRunManager>();
                var run = await runs.FindByIdAsync(runId);
                var statement = Assert.Single(await services.GetRequiredService<IPayRunService>().ListStatementsAsync(run));

                Assert.DoesNotContain(run.Issues, issue => issue.IsBlocker);

                statement.Status = PayStatementStatus.Paid;
                statement.ProcessedUtc = DateTime.UtcNow;
                await services.GetRequiredService<PayStatementStore>().UpdateAsync(statement);

                run.Status = PayRunStatus.Paid;
                await runs.UpdateAsync(run);

                return statement;
            });
        }

        public ValueTask DisposeAsync()
            => Harness.DisposeAsync();
    }
}
