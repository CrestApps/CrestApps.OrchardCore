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
    public async Task ARecordThatSeveralPeriodsHandOut_IsPaidOnce()
    {
        // Arrange: two runs over some of the same days left the hours, and a payout of then is entered after they were paid.
        var payouts = new PayoutSource();
        var (harness, setup, regular) = await LeaveHoursAsync(services => services.AddSingleton<IPayInputSource>(payouts));

        await using var _ = harness;

        var overlapping = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(-7));

        await CalculateAsync(harness, overlapping);
        await OnRunAsync(harness, overlapping, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));
        await PayRunProcessingTests.ApproveAsync(harness, setup with { RunId = overlapping });
        await ProcessAsync(harness, overlapping);
        await LockAsync(harness, _periodStart);

        payouts.Input = new PayInput { SourceKind = payouts.SourceKind, SourceId = "payout", StaffMemberId = setup.StaffMemberId, PayCodeId = regular, Date = _periodStart.AddDays(-2), Hours = 5, Rate = 20 };

        var next = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Locked, 10, regular);

        // Act
        var run = await CalculateAsync(harness, next);

        // Assert: 10 hours of this period, 8 that were left and 5 of the payout.
        Assert.Equal(460, run.Totals.Gross);
        Assert.StartsWith("This run also pays the hours of", Assert.Single(run.Issues).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HoursPaidAnotherWay_AreNotPaidAgain()
    {
        // Arrange
        var (harness, setup, regular) = await LeaveHoursAsync();

        await using var _ = harness;

        await LockAsync(harness, _periodStart);

        var next = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Locked, 10, regular);

        var before = await CalculateAsync(harness, next);

        // Act
        var settled = await OnRunAsync(harness, next, (services, run) => services.GetRequiredService<PayRunInputService>().SettleLeftHoursAsync(run, setup.StaffMemberId, setup.RunId, _clerk));
        var after = await FindRunAsync(harness, next);
        var tooLate = await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<PayRunInputService>().SettleLeftHoursAsync(run, setup.StaffMemberId, setup.RunId, _clerk));

        // Assert
        Assert.Equal(setup.RunId, Assert.Single(before.Issues).LeftByRunId);
        Assert.Equal(360, before.Totals.Gross);
        Assert.Null(settled.Error);
        Assert.False(settled.NeedsCalculation);
        Assert.Equal(200, after.Totals.Gross);
        Assert.Empty(after.Issues);
        Assert.Empty((await FindRunAsync(harness, setup.RunId)).LeftForLaterIds);
        Assert.Equal("The pay run was processed or cancelled.", tooLate.Error);
    }

    // A run that stopped half-way has the hours on its statements already.
    [Fact]
    public async Task HoursThatAnotherRunIsPaying_AreNotMarkedAsPaidAnotherWay()
    {
        // Arrange
        var (harness, setup, regular) = await LeaveHoursAsync();

        await using var _ = harness;

        await LockAsync(harness, _periodStart);

        var paying = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));
        var next = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(28));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Locked, 10, regular);
        await CalculateAsync(harness, paying);
        await CalculateAsync(harness, next);
        await OnRunAsync(harness, paying, async (services, run) =>
        {
            run.Status = PayRunStatus.Processing;
            await services.GetRequiredService<IPayRunManager>().UpdateAsync(run);

            return true;
        });

        // Act
        var settled = await OnRunAsync(harness, next, (services, run) => services.GetRequiredService<PayRunInputService>().SettleLeftHoursAsync(run, setup.StaffMemberId, setup.RunId, _clerk));

        // Assert
        Assert.Equal("Another pay run that could pay these hours was processed, or is being processed. Calculate this run again once it is done.", settled.Error);
        Assert.Equal([setup.StaffMemberId], (await FindRunAsync(harness, setup.RunId)).LeftForLaterIds);
    }

    [Fact]
    public async Task HoursOfAnotherPeriod_KeepWaiting_WhenOnePeriodIsPaidAnotherWay()
    {
        // Arrange: two periods in a row are left for later, and the third run pays both.
        var (harness, setup, regular) = await LeaveHoursAsync();

        await using var _ = harness;

        var second = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Open, 10, regular);
        await CalculateAsync(harness, second);
        await OnRunAsync(harness, second, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));
        await PayRunProcessingTests.ApproveAsync(harness, setup with { RunId = second });
        await ProcessAsync(harness, second);
        await LockAsync(harness, _periodStart);

        var third = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(28));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(28), TimesheetStatus.Locked, 4, regular);

        var before = await CalculateAsync(harness, third);

        // Act
        var settled = await OnRunAsync(harness, third, (services, run) => services.GetRequiredService<PayRunInputService>().SettleLeftHoursAsync(run, setup.StaffMemberId, setup.RunId, _clerk));
        var again = await OnRunAsync(harness, third, (services, run) => services.GetRequiredService<PayRunInputService>().SettleLeftHoursAsync(run, setup.StaffMemberId, setup.RunId, _clerk));

        // Assert
        Assert.Equal([setup.RunId, second], before.Issues.Select(issue => issue.LeftByRunId));
        Assert.Null(settled.Error);
        Assert.Equal("These hours are not waiting any more. Calculate the run again.", again.Error);

        var after = await FindRunAsync(harness, third);

        Assert.Equal((_periodStart.AddDays(14), _periodStart.AddDays(27)), (Assert.Single(after.Issues).LeftFrom, after.Issues[0].LeftTo));
        Assert.Equal([setup.StaffMemberId], (await FindRunAsync(harness, second)).LeftForLaterIds);
    }

    [Fact]
    public async Task HoursLeftForSomeoneTheRunDoesNotPay_DoNotStopIt()
    {
        // Arrange: Lee's hours were left for later, and another run names other people only.
        var (harness, setup, _) = await LeaveHoursAsync();

        await using var disposing = harness;

        var other = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));

        await OnRunAsync(harness, other, async (services, run) =>
        {
            run.StaffMemberIds = ["someone-else"];
            await services.GetRequiredService<IPayRunManager>().UpdateAsync(run);

            return true;
        });

        // Act
        var run = await CalculateAsync(harness, other);

        // Assert: what happens to Lee's hours later is not a change of this run.
        Assert.Empty(run.InputsVersions);
    }

    [Fact]
    public async Task ZeroHoursOnTheNextRun_LeaveAllOfThemForLaterAgain()
    {
        // Arrange
        var (harness, setup, regular) = await LeaveHoursAsync();

        await using var _ = harness;

        await LockAsync(harness, _periodStart);

        var next = await AddRunAsync(harness, setup.RunId, _periodStart.AddDays(14));

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart.AddDays(14), TimesheetStatus.Open, 10, regular);
        await CalculateAsync(harness, next);

        // Act
        await OnRunAsync(harness, next, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));

        // Assert
        var run = await FindRunAsync(harness, next);

        Assert.Equal(0, run.Totals.Gross);
        Assert.Empty(run.Issues);
    }

    [Fact]
    public async Task CalculatingSomeoneElse_DoesNotHideAnInputThatIsNotCalculatedYet()
    {
        // Arrange: Lee's input is stored, and the calculation that should follow didn't happen.
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await CalculateAsync(harness, setup.RunId);
        await harness.RunAsync(async services =>
        {
            var inputs = services.GetRequiredService<IPayRunInputManager>();
            var bonus = await inputs.NewAsync();

            bonus.RunId = setup.RunId;
            bonus.StaffMemberId = setup.StaffMemberId;
            bonus.PayCodeId = setup.BonusCodeId;
            bonus.Amount = 100;
            await inputs.CreateAsync(bonus);
        });

        // Act
        await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<IPayRunService>().CalculateAsync(run, _clerk, ["someone-else"]));

        var submitted = await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<IPayRunService>().SubmitAsync(run, _clerk));

        // Assert
        Assert.StartsWith("The inputs changed since the pay run was calculated", Assert.Single(submitted.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovingTheLastInputOfAnOffCycleRun_RemovesThePay()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var offCycle = await AddRunAsync(harness, setup.RunId, _periodStart, PayRunType.OffCycle);

        await AddBonusAsync(harness, setup with { RunId = offCycle });

        var before = await CalculateAsync(harness, offCycle);

        // Act
        await OnRunAsync(harness, offCycle, async (services, run) =>
        {
            var inputs = services.GetRequiredService<PayRunInputService>();

            return await inputs.RemoveAsync(run, (await inputs.ListByRunAsync(run)).Single(), _clerk);
        });

        // Assert
        var after = await FindRunAsync(harness, offCycle);

        Assert.Equal(1, before.Totals.Statements);
        Assert.Equal(0, after.Totals.Statements);
        Assert.True(Assert.Single(after.Issues).IsBlocker);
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

    // Lee's time sheet of the first period is late: the run of the period left its 8 hours for later, and is paid.
    private static async Task<(CalendarTestHarness Harness, PayRunTests.Setup Setup, string RegularCodeId)> LeaveHoursAsync(Action<IServiceCollection> configure = null)
    {
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        var harness = await PayRunTests.CreateHarnessAsync(services =>
        {
            services.AddWorkforceTimeClockCore();
            PayRunProcessingTests.AddPayments(services, context, deposits: false, checks: true);
            configure?.Invoke(services);
        });
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);
        var regular = await RemoveTypedHoursAsync(harness, setup.RunId);

        await AddTimesheetAsync(harness, setup.StaffMemberId, _periodStart, TimesheetStatus.Open, 8, regular);
        await CalculateAsync(harness, setup.RunId);
        await OnRunAsync(harness, setup.RunId, (services, run) => services.GetRequiredService<PayRunInputService>().PayLaterAsync(run, setup.StaffMemberId, _clerk));
        await PayRunProcessingTests.ApproveAsync(harness, setup);
        await ProcessAsync(harness, setup.RunId);

        return (harness, setup, regular);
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

    private static Task<string> AddRunAsync(CalendarTestHarness harness, string likeRunId, DateOnly periodStart, PayRunType type = PayRunType.Regular)
        => OnRunAsync(harness, likeRunId, async (services, like) =>
        {
            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.NewAsync();

            run.Type = type;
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

    // Like a payout of time off: it is handed out for every period that ends after its day, until a run took it.
    private sealed class PayoutSource : IPayInputSource
    {
        public PayInput Input { get; set; }

        public string SourceKind => "Payout";

        public Task<IReadOnlyList<PayInput>> GetInputsAsync(PayInputQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PayInput>>(Input is not null && Input.Date <= query.PeriodEnd ? [Input] : []);

        public Task MarkConsumedAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task ReleaseAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
