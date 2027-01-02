using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// A pay run stops when a tax that may be owed wasn't calculated, when it is calculated and again just before it pays,
/// unless the employer recorded that the tax is calculated elsewhere.
/// </summary>
public sealed class PayRunTaxGateTests
{
    private static readonly System.Security.Claims.ClaimsPrincipal _preparer = CalendarTestHarness.User("preparer", PayrollPermissions.PreparePayRuns.Name);

    [Fact]
    public async Task ARunPaidAfterItsRuleEnded_HasABlockerNamingTheTax_AndCantBeSubmitted()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync();

        var setup = await PayRunTests.SetUpAsync(harness);

        await EndRuleAsync(harness, new DateOnly(2026, 11, 19));

        var (issues, submitted) = await CalculateAsync(harness, setup);
        var issue = Assert.Single(issues, candidate => candidate.IsBlocker);

        Assert.Equal((IncomeTaxProblemCodes.RuleEnded, "US-SS", "US"), (issue.Code, issue.TaxCode, issue.Jurisdiction));
        Assert.False(submitted);

        // The pay date itself is still covered on the rule's last day.
        await EndRuleAsync(harness, new DateOnly(2026, 11, 20));

        (issues, submitted) = await CalculateAsync(harness, setup);

        Assert.DoesNotContain(issues, candidate => candidate.IsBlocker);
        Assert.True(submitted);
    }

    [Fact]
    public async Task ARunApprovedBeforeTheRuleEnded_IsRefusedByProcess_WithNothingChanged()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync();

        var setup = await PayRunTests.SetUpAsync(harness);

        await PayRunProcessingTests.ApproveAsync(harness, setup);
        await EndRuleAsync(harness, new DateOnly(2026, 11, 19));

        var result = await harness.RunAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId);

            return await services.GetRequiredService<IPayRunService>().ProcessAsync(run, _preparer);
        });

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Contains("US-SS", StringComparison.Ordinal) && error.Contains("Lee Park", StringComparison.Ordinal));

        var (status, statements) = await harness.RunAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId);

            return (run.Status, await services.GetRequiredService<PayStatementStore>().ListAsync(index => index.RunId == setup.RunId));
        }, commit: false);

        Assert.Equal(PayRunStatus.Approved, status);
        Assert.All(statements, statement => Assert.Equal((PayStatementStatus.Draft, null), (statement.Status, statement.Number)));
    }

    [Theory]
    [InlineData("US", null, 0, true)]
    [InlineData("US", "US-SS", 0, true)]
    [InlineData("US", "US-SS", -1, false)]
    [InlineData("US", "US-FUTA", 0, false)]
    [InlineData("US-MI", null, 0, false)]
    public async Task ATaxCalculatedElsewhere_IsAWarningUntilItsLastDay(string jurisdiction, string taxCode, int lastDayAfterPayDate, bool covered)
    {
        await using var harness = await PayRunTests.CreateHarnessAsync();

        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.TaxExceptions =
        [
            new EmployerTaxException { Jurisdiction = jurisdiction.ToLowerInvariant(), TaxCode = taxCode, Reason = "Paid by Northwind Payroll", LastDay = new DateOnly(2026, 11, 20).AddDays(lastDayAfterPayDate) },
        ]);

        await EndRuleAsync(harness, new DateOnly(2026, 11, 19));

        var (issues, submitted) = await CalculateAsync(harness, setup);

        Assert.Equal(covered, submitted);
        Assert.Equal(covered, issues.Any(issue => !issue.IsBlocker && issue.Message.Contains("Northwind Payroll", StringComparison.Ordinal)));

        var recorded = await harness.RunAsync(async services => (await services.GetRequiredService<IEmployerManager>().FindByIdAsync(setup.EmployerId)).TaxExceptions.Single(), commit: false);

        Assert.Equal(jurisdiction, recorded.Jurisdiction);
        Assert.NotNull(recorded.RecordedUtc);
    }

    [Fact]
    public async Task AnException_NeedsAJurisdiction_AReason_AndALastDay()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync();

        var errors = await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.NewAsync();

            employer.Name = "Fabrikam";
            employer.Currency = "USD";
            employer.TaxExceptions = [new EmployerTaxException { Reason = "No place" }, new EmployerTaxException { Jurisdiction = "US" }];

            return (await employers.ValidateAsync(employer)).Errors.Where(error => error.MemberNames.Contains(nameof(Employer.TaxExceptions))).ToList();
        }, commit: false);

        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public async Task AnEmployerWithoutARegistration_IsWarned_NotStopped()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync();

        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.Registrations = []);
        var (issues, submitted) = await CalculateAsync(harness, setup);

        Assert.Contains(issues, issue => !issue.IsBlocker && issue.Message.Contains("no tax registration", StringComparison.Ordinal));
        Assert.True(submitted);
    }

    [Fact]
    public async Task ACountryPacksTaxesWithNoRule_StopTheRun()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddIncomeTaxCountry("US"));

        await harness.RunAsync(services => services.GetRequiredService<IIncomeTaxCoverageManager>().CreateAsync(new IncomeTaxCoverage { Jurisdiction = "US", TaxCode = "US-FIT" }).AsTask());

        var setup = await PayRunTests.SetUpAsync(harness);
        var (issues, submitted) = await CalculateAsync(harness, setup);

        Assert.False(submitted);
        Assert.Contains(issues, issue => issue.IsBlocker && issue.Code == IncomeTaxProblemCodes.NoRuleForJurisdiction && issue.TaxCode == "US-FIT");
    }

    [Fact]
    public async Task ACountryPackWithNoListOfItsTaxes_StopsTheRun()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddIncomeTaxCountry("US"));

        var setup = await PayRunTests.SetUpAsync(harness);
        var (issues, submitted) = await CalculateAsync(harness, setup);

        Assert.False(submitted);
        Assert.Contains(issues, issue => issue.IsBlocker && issue.Code == IncomeTaxProblemCodes.NoExpectedTaxes);
    }

    private static Task EndRuleAsync(CalendarTestHarness harness, DateOnly lastDay)
        => harness.RunAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
            var rule = (await rules.ListAsync()).Single();

            rule.EffectiveTo = lastDay;
            await rules.UpdateAsync(rule);
        });

    private static async Task<(IList<PayRunIssue> Issues, bool Submitted)> CalculateAsync(CalendarTestHarness harness, PayRunTests.Setup setup)
        => await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IPayRunService>();
            var runs = services.GetRequiredService<IPayRunManager>();

            Assert.True((await service.CalculateAsync(await runs.FindByIdAsync(setup.RunId), _preparer)).Succeeded);

            var run = await runs.FindByIdAsync(setup.RunId);
            var issues = run.Issues.ToList();

            return ((IList<PayRunIssue>)issues, (await service.SubmitAsync(run, _preparer)).Succeeded);
        });
}
