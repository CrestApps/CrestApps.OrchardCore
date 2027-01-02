using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Workforce;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// A pay run stops at a time sheet nobody approved and locked, or that is not there, and says who has hours it does not pay.
/// </summary>
public sealed class PayRunTimesheetIssuesTests
{
    private static readonly DateOnly _periodStart = new(2026, 11, 1);

    [Theory]
    [InlineData(TimesheetStatus.Open, "The time sheet has not been handed in.")]
    [InlineData(TimesheetStatus.Submitted, "The time sheet is waiting for approval.")]
    [InlineData(TimesheetStatus.Rejected, "The time sheet was sent back and not handed in again.")]
    [InlineData(TimesheetStatus.Approved, "The time sheet is approved and not locked yet. Lock it to pay its hours.")]
    [InlineData(TimesheetStatus.Locked, null)]
    public async Task ATimesheetThatIsNotLocked_BlocksTheRun(TimesheetStatus status, string expected)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await AddTimesheetAsync(harness, setup.StaffMemberId, status);

        // Act
        var issues = await CalculateAsync(harness, setup.RunId);

        // Assert
        if (expected is null)
        {
            Assert.Empty(issues);

            return;
        }

        var (person, message, isBlocker) = Assert.Single(issues);

        Assert.Equal((setup.StaffMemberId, true), (person, isBlocker));
        Assert.StartsWith(expected, message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AZeroTypedForATimesheetThatIsLate_PaysTheOthersNow()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await AddTimesheetAsync(harness, setup.StaffMemberId, TimesheetStatus.Open);

        // Act: 80 hours are typed, which the late time sheet would pay again, and then 0.
        var hours = await CalculateAsync(harness, setup.RunId);

        await harness.RunAsync(async services =>
        {
            var inputs = services.GetRequiredService<IPayRunInputManager>();
            var typed = Assert.Single(await inputs.ListByRunAsync(setup.RunId));

            typed.Hours = 0;
            await inputs.UpdateAsync(typed);
        });

        var zero = await CalculateAsync(harness, setup.RunId);

        // Assert
        Assert.True(Assert.Single(hours).IsBlocker);
        Assert.Empty(zero);
    }

    [Fact]
    public async Task AMissingTimesheet_BlocksTheRun_UntilItsHoursAreTyped()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var hours = await harness.RunAsync(async services => Assert.Single(await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(setup.RunId)), commit: false);

        // Act
        var typed = await CalculateAsync(harness, setup.RunId);

        await harness.RunAsync(async services =>
        {
            var inputs = services.GetRequiredService<IPayRunInputManager>();

            await inputs.DeleteAsync(await inputs.FindByIdAsync(hours.ItemId));
        });

        var missing = await CalculateAsync(harness, setup.RunId);

        // Assert
        Assert.Empty(typed);

        var (person, message, isBlocker) = Assert.Single(missing);

        Assert.Equal((setup.StaffMemberId, true), (person, isBlocker));
        Assert.StartsWith("There is no time sheet for the period.", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("salaried")]
    [InlineData("contractor")]
    [InlineData("left")]
    [InlineData("supplemental")]
    public async Task APersonWithoutHoursToPay_NeedsNoTimesheet(string reason)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness, profileSetup: profile =>
        {
            profile.OvertimeStatus = reason == "salaried" ? OvertimeStatus.Exempt : OvertimeStatus.NonExempt;
            profile.WorkerType = reason == "contractor" ? PayWorkerType.Contractor : PayWorkerType.Employee;

            return Task.CompletedTask;
        });

        await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var person = await staff.FindByIdAsync(setup.StaffMemberId);

            person.TerminationDate = reason == "left" ? _periodStart.AddDays(-1) : null;

            if (reason == "salaried")
            {
                person.Put(new StaffPayRates { PayBasis = StaffPayBasis.Salary, AnnualSalary = 52000 });
            }

            await staff.UpdateAsync(person);

            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.FindByIdAsync(setup.RunId);

            run.Type = reason == "supplemental" ? PayRunType.Supplemental : PayRunType.Regular;
            await runs.UpdateAsync(run);

            // The hours the setup types on the run would answer for the time sheet.
            var inputs = services.GetRequiredService<IPayRunInputManager>();
            var typed = Assert.Single(await inputs.ListByRunAsync(setup.RunId));

            typed.Hours = null;
            typed.Amount = 100;
            await inputs.UpdateAsync(typed);
        });

        // Act
        var issues = await CalculateAsync(harness, setup.RunId);

        // Assert
        Assert.DoesNotContain(issues, issue => issue.Message.Contains("time sheet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APersonWithHoursAndNoPayProfile_IsNamed_WithoutStoppingTheOthers()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var sam = await WorkforceTests.AddWorkerAsync(harness, "Sam Ito");

        await AddTimesheetAsync(harness, sam.ItemId, TimesheetStatus.Locked);

        // Act
        var issues = await CalculateAsync(harness, setup.RunId);

        // Assert
        var (person, message, isBlocker) = Assert.Single(issues);

        Assert.Equal((sam.ItemId, false), (person, isBlocker));
        Assert.Contains("they have no pay profile", message, StringComparison.Ordinal);
    }

    private static Task<CalendarTestHarness> CreateAsync()
        => PayRunTests.CreateHarnessAsync(services => services.AddWorkforceTimeClockCore());

    private static Task AddTimesheetAsync(CalendarTestHarness harness, string workerId, TimesheetStatus status)
        => harness.RunAsync(async services => await services.GetRequiredService<ISession>().SaveAsync(new Timesheet
        {
            ItemId = UniqueId.GenerateId(),
            WorkerId = workerId,
            PeriodStart = _periodStart,
            PeriodEnd = _periodStart.AddDays(13),
            Status = status,
            Lines = [new TimesheetLine { Date = _periodStart, Hours = 8 }],
        }, false, WorkforceConstants.CollectionName));

    private static async Task<IReadOnlyList<(string Person, string Message, bool IsBlocker)>> CalculateAsync(CalendarTestHarness harness, string runId)
    {
        await harness.RunAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId);
            var result = await services.GetRequiredService<IPayRunService>().CalculateAsync(run, CalendarTestHarness.User("preparer", PayrollPermissions.PreparePayRuns.Name));

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });

        return await harness.RunAsync(async services => (await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId)).Issues
            .Select(issue => (issue.StaffMemberId, issue.Message, issue.IsBlocker))
            .ToList(), commit: false);
    }
}
