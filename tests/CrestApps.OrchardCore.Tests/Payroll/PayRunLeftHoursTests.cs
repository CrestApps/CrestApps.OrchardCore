using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Workforce;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Hours that are left out of a pay run because their time sheet is late are paid in the next one, once; and nobody is paid
/// by a calculation that doesn't know the inputs of the run.
/// </summary>
public sealed class PayRunLeftHoursTests
{
    private static readonly DateOnly _periodStart = new(2026, 11, 1);

    private static readonly System.Security.Claims.ClaimsPrincipal _clerk = CalendarTestHarness.User("clerk", PayrollPermissions.PreparePayRuns.Name, PayrollPermissions.ProcessPayRuns.Name);

    [Fact]
    public async Task HoursLeftForLater_ArePaidOnce_WhenTheTimesheetIsLocked()
    {
        // Arrange: Lee's time sheet of the first period is late, and the run leaves it for later.
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        await using var harness = await PayRunTests.CreateHarnessAsync(services =>
        {
            services.AddWorkforceTimeClockCore();
            PayRunProcessingTests.AddPayments(services, context, deposits: false, checks: true);
        });
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);
        var regular = await RemoveTypedHoursAsync(harness, setup.RunId);

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart, TimesheetStatus.Open, 8, regular);
        await CalculateAsync(harness, setup.RunId);

        var blocked = await FindRunAsync(harness, setup.RunId);
        var left = await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));
        var again = await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));
        var first = await FindRunAsync(harness, setup.RunId);

        await PayRunProcessingTests.ApproveAsync(harness, setup);

        // Act: the next run comes while the time sheet is still late, then the time sheet is locked.
        var second = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));
        var beforeProcessing = await CalculateAsync(harness, second);

        await ProcessAsync(harness, setup.RunId);
        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Locked, 10, regular);

        var stillLate = await CalculateAsync(harness, second);

        await LockAsync(harness, _periodStart);

        var paid = await CalculateAsync(harness, second);

        await PayRunProcessingTests.ApproveAsync(harness, setup with { RunId = second });
        await ProcessAsync(harness, second);

        var third = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(28));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(28), TimesheetStatus.Locked, 4, regular);

        var afterwards = await CalculateAsync(harness, third);

        // Assert
        Assert.True(Assert.Single(blocked.Issues).CanPayLater);
        Assert.Null(left.Error);
        Assert.Equal("Hours are entered for this person on the run already. Remove them first.", again.Error);
        Assert.Empty(first.Issues);
        Assert.Equal([setup.StaffMemberId], first.LeftForLaterIds);
        Assert.Equal(0, first.Totals.Gross);
        Assert.Equal(0, beforeProcessing.Totals.Gross);

        Assert.Equal(200, stillLate.Totals.Gross);
        Assert.Contains("this run doesn't pay them yet. The time sheet has not been handed in.", Assert.Single(stillLate.Issues).Message, StringComparison.Ordinal);

        Assert.Equal(360, paid.Totals.Gross);
        Assert.StartsWith("This run also pays the hours of", Assert.Single(paid.Issues).Message, StringComparison.Ordinal);
        Assert.False(paid.Issues[0].IsBlocker);

        Assert.Equal(80, afterwards.Totals.Gross);
        Assert.Empty(afterwards.Issues);
    }

    [Fact]
    public async Task SomeoneTheRunDoesNotPay_GetsNoInput()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services =>
        {
            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = (await profiles.ListByEmployersAsync([setup.EmployerId])).Single();

            profile.PayScheduleId = "another-schedule";
            await profiles.UpdateAsync(profile);
        });

        // Act
        var result = await AddBonusAsync(harness, setup);
        var run = await CalculateAsync(harness, setup.RunId);

        // Assert: what came in another way, such as with a file, is told of.
        Assert.StartsWith("This pay run doesn't pay that person", result.Error, StringComparison.Ordinal);
        Assert.Contains(run.Issues, issue => issue.StaffMemberId == setup.StaffMemberId && issue.Message.StartsWith("The run has an input for them", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnInputTheRunWasNotCalculatedWith_StopsThePayment()
    {
        // Arrange: the year is closed, so the approved run can't be calculated again.
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        await using var harness = await PayRunTests.CreateHarnessAsync(services => PayRunProcessingTests.AddPayments(services, context, deposits: false, checks: true));
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);

        await PayRunProcessingTests.ApproveAsync(harness, setup);
        await SetClosedYearsAsync(harness, setup.EmployerId, [2026]);

        // Act
        var result = await AddBonusAsync(harness, setup);

        await SetClosedYearsAsync(harness, setup.EmployerId, []);

        var processed = await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<IPayRunService>().ProcessAsync(run, _clerk));
        var input = (await harness.RunAsync(async services => await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(setup.RunId), commit: false)).Single(entry => entry.PayCodeId == setup.BonusCodeId);

        // Assert: the clerk entered pay, so the clerk can't approve it, although no web request says who it was.
        Assert.Null(result.Error);
        Assert.True(result.NeedsCalculation);
        Assert.Contains("2026", Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.StartsWith("The inputs changed since the pay run was calculated", Assert.Single(processed.Errors), StringComparison.Ordinal);
        Assert.Equal("clerk", input.EnteredById);
    }

    private static Task<PayRunInputResult> AddBonusAsync(CalendarTestHarness harness, PayRunTests.Setup setup)
        => OnRunAsync(harness, setup.RunId, async (services, run) =>
        {
            var inputs = services.GetRequiredService<PayRunInputService>();
            var bonus = await inputs.NewAsync();

            bonus.StaffMemberId = setup.StaffMemberId;
            bonus.PayCodeId = setup.BonusCodeId;
            bonus.Amount = 100;

            return await inputs.AddAsync(run, bonus, _clerk);
        });

    private static Task SetClosedYearsAsync(CalendarTestHarness harness, string employerId, IList<int> years)
        => harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(employerId);

            employer.ClosedYears = [.. years];
            await employers.UpdateAsync(employer);
        });

    // The setup types 80 hours on its run. Returns the pay code of regular hours.
    private static Task<string> RemoveTypedHoursAsync(CalendarTestHarness harness, string runId)
        => harness.RunAsync(async services =>
        {
            var inputs = services.GetRequiredService<IPayRunInputManager>();
            var typed = (await inputs.ListByRunAsync(runId)).Single();

            await inputs.DeleteAsync(typed);

            return typed.PayCodeId;
        });

    private static Task<string> AddRunAsync(CalendarTestHarness harness, string likeRunId, DateOnly periodStart)
        => OnRunAsync(harness, likeRunId, async (services, like) =>
        {
            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.NewAsync();

            run.EmployerId = like.EmployerId;
            run.PayScheduleId = like.PayScheduleId;
            run.PeriodStart = periodStart;
            run.PeriodEnd = periodStart.AddDays(13);
            run.PayDate = periodStart.AddDays(19);
            await runs.CreateAsync(run);

            return run.ItemId;
        });

    private static Task AddTimesheetAsync(CalendarTestHarness harness, string workerId, DateOnly periodStart, TimesheetStatus status, decimal hours, string payCodeId)
        => harness.RunAsync(async services => await services.GetRequiredService<ISession>().SaveAsync(new Timesheet
        {
            ItemId = UniqueId.GenerateId(),
            WorkerId = workerId,
            PeriodStart = periodStart,
            PeriodEnd = periodStart.AddDays(13),
            Status = status,
            Lines = [new TimesheetLine { Date = periodStart, Hours = hours, PayCodeId = payCodeId }],
        }, false, WorkforceConstants.CollectionName));

    private static Task LockAsync(CalendarTestHarness harness, DateOnly periodStart)
        => harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var timesheets = await session.Query<Timesheet>(collection: WorkforceConstants.CollectionName).ListAsync();
            var timesheet = timesheets.Single(entry => entry.PeriodStart == periodStart);

            timesheet.Status = TimesheetStatus.Locked;
            await session.SaveAsync(timesheet, false, WorkforceConstants.CollectionName);
        });

    private static async Task ProcessAsync(CalendarTestHarness harness, string runId)
    {
        var result = await OnRunAsync(harness, runId, (services, run) => services.GetRequiredService<IPayRunService>().ProcessAsync(run, _clerk));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    private static async Task<PayRun> CalculateAsync(CalendarTestHarness harness, string runId)
    {
        var result = await OnRunAsync(harness, runId, (services, run) => services.GetRequiredService<IPayRunService>().CalculateAsync(run, _clerk));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return await FindRunAsync(harness, runId);
    }

    private static Task<PayRun> FindRunAsync(CalendarTestHarness harness, string runId)
        => OnRunAsync(harness, runId, (_, run) => Task.FromResult(run));

    private static Task<T> OnRunAsync<T>(CalendarTestHarness harness, string runId, Func<IServiceProvider, PayRun, Task<T>> action)
        => harness.RunAsync(async services => await action(services, await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId)));
}
