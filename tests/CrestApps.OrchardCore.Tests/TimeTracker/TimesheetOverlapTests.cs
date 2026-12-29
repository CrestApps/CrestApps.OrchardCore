using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// Timesheets and time approvals whose periods differ: a timesheet follows the calendar of its time clock policy, a time
/// approval the person's pay schedule. Submitted time stays with its approvers, and an entry is approved, posted and
/// opened by one approval only.
/// </summary>
public sealed class TimesheetOverlapTests
{
    // Tuesday 9:00 in New York of the weeks of Monday 30 November and Monday 7 December 2026.
    private static readonly DateTime _week1 = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _week2 = new(2026, 12, 8, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _monday1 = new(2026, 11, 30);
    private static readonly DateOnly _monday2 = new(2026, 12, 7);
    private static readonly DateOnly _sunday1 = new(2026, 12, 6);
    private static readonly DateOnly _sunday2 = new(2026, 12, 13);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TimesheetOfOneWeek_WhileTheTwoWeekPeriodWaits_ApprovesNothing(bool firstWeek)
    {
        // Arrange: Ana submitted two weeks.
        await using var kit = await CreateAsync(twoWeeks: true);
        await AddBothAsync(kit);
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Act
        var result = firstWeek ? await ApprovePeriodAsync(kit, _monday1, _sunday1) : await ApprovePeriodAsync(kit, _monday2, _sunday2);

        // Assert
        Assert.Equal((TimeApprovalErrors.RequestPending, submitted.Approval.ItemId), (result.Code, result.Approval.ItemId));
        await AssertHeldAsync(kit, "e1", submitted.Approval.ItemId, TimeEntryApprovalState.Submitted);
        await AssertHeldAsync(kit, "e2", submitted.Approval.ItemId, TimeEntryApprovalState.Submitted);
        Assert.Empty(await kit.ItemsAsync());
    }

    [Fact]
    public async Task TimesheetOfTwoWeeks_WhileItsSecondWeekWaits_ApprovesNothing()
    {
        // Arrange: Ana submitted the second week only.
        await using var kit = await CreateAsync();
        await AddBothAsync(kit);
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 8));

        // Act
        var result = await ApprovePeriodAsync(kit, _monday1, _sunday2);

        // Assert
        Assert.Equal((TimeApprovalErrors.RequestPending, submitted.Approval.ItemId), (result.Code, result.Approval.ItemId));
        await AssertHeldAsync(kit, "e1", null, TimeEntryApprovalState.Open);
        await AssertHeldAsync(kit, "e2", submitted.Approval.ItemId, TimeEntryApprovalState.Submitted);
        Assert.Empty(await kit.ItemsAsync());
    }

    [Fact]
    public async Task TimesheetOfTwoWeeks_AfterItsFirstWeekIsPosted_TakesTheOtherWeekOnly()
    {
        // Arrange: the first week, which starts the same day, is approved and posted.
        await using var kit = await CreateAsync();
        await AddBothAsync(kit);
        var first = await kit.SubmitAsync(new DateOnly(2026, 12, 1));
        await kit.ApproveAsync(first.Approval.ItemId);

        // Act
        var second = await ApprovePeriodAsync(kit, _monday1, _sunday2);

        // Assert: each entry is one approval's, and billed once.
        Assert.True(second.Succeeded, string.Join(" ", second.Errors));
        Assert.NotEqual(first.Approval.ItemId, second.Approval.ItemId);
        Assert.Equal(30, second.Approval.TotalMinutes);
        await AssertHeldAsync(kit, "e1", first.Approval.ItemId, TimeEntryApprovalState.Posted);
        await AssertHeldAsync(kit, "e2", second.Approval.ItemId, TimeEntryApprovalState.Posted);
        Assert.Equal(["e1", "e2"], (await kit.ItemsAsync()).Select(item => item.SourceId).Order());

        // The second approval's page lists its own time.
        var (_, minutes, _) = await kit.Harness.RunAsync(services => services.GetRequiredService<TimeApprovalPeriodReader>()
            .ReadAsync(TimeApprovalKit.UserId, _monday1, _sunday2, second.Approval.TimeZoneId, second.Approval, TestContext.Current.CancellationToken));
        Assert.Equal(30, minutes);

        // Act: the second approval is taken back.
        var recalled = await kit.RecallAsync(second.Approval.ItemId);

        // Assert: the first week stays posted and billed.
        Assert.True(recalled.Succeeded, string.Join(" ", recalled.Errors));
        await AssertHeldAsync(kit, "e1", first.Approval.ItemId, TimeEntryApprovalState.Posted);
        await AssertHeldAsync(kit, "e2", null, TimeEntryApprovalState.Open);
        Assert.Equal("e1", Assert.Single(await kit.ItemsAsync()).SourceId);
    }

    [Fact]
    public async Task TimesheetOfOneWeek_AfterTheTwoWeeksArePosted_ChangesNothing()
    {
        // Arrange
        await using var kit = await CreateAsync(twoWeeks: true);
        await AddBothAsync(kit);
        var both = await kit.SubmitAsync(new DateOnly(2026, 12, 1));
        await kit.ApproveAsync(both.Approval.ItemId);

        // Act
        var result = await ApprovePeriodAsync(kit, _monday2, _sunday2);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(both.Approval.ItemId, result.Approval.ItemId);
        Assert.Null(await kit.FindAsync(_monday2));
        await AssertHeldAsync(kit, "e2", both.Approval.ItemId, TimeEntryApprovalState.Posted);
        Assert.Equal(2, (await kit.ItemsAsync()).Count);
    }

    [Fact]
    public async Task TwoWeeksSubmitted_AfterATimesheetOfOne_AreSentBackWithoutTheApprovedWeek()
    {
        // Arrange: the timesheet of the first week is approved, then Ana submits the two weeks.
        await using var kit = await CreateAsync(twoWeeks: true);
        await AddBothAsync(kit);
        var first = await ApprovePeriodAsync(kit, _monday1, _sunday1);
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Act
        var rejected = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>()
            .RejectAsync(submitted.Approval.ItemId, "manager", "Split the time.", TestContext.Current.CancellationToken));

        // Assert: the request was about the second week, and only that week is open again.
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal(30, submitted.Approval.TotalMinutes);
        Assert.True(rejected.Succeeded, string.Join(" ", rejected.Errors));
        await AssertHeldAsync(kit, "e1", first.Approval.ItemId, TimeEntryApprovalState.Posted);
        await AssertHeldAsync(kit, "e2", null, TimeEntryApprovalState.Open);
        Assert.Equal("e1", Assert.Single(await kit.ItemsAsync()).SourceId);
    }

    [Fact]
    public async Task TimeApprovedInAnotherPeriod_IsNotSubmittedAgain()
    {
        // Arrange
        await using var kit = await CreateAsync(twoWeeks: true);
        await AddBothAsync(kit);
        await ApprovePeriodAsync(kit, _monday1, _sunday1);
        await ApprovePeriodAsync(kit, _monday2, _sunday2);

        // Act
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Assert
        Assert.Equal(TimeApprovalErrors.AlreadyApproved, submitted.Code);
    }

    [Theory]
    [InlineData(ApprovalStatus.Canceled)]
    [InlineData(ApprovalStatus.Approved)]
    public async Task TimesheetApproval_WhenTheRequestIsClosed_ApprovesThePeriod(ApprovalStatus status)
    {
        // Arrange: a period imported as submitted names a request that nobody can decide.
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _week1, 60);
        await kit.SubmitAsync(new DateOnly(2026, 12, 1));
        Mock.Get(kit.Harness.Services.GetRequiredService<IApprovalRequestManager>())
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new ApprovalRequest { ItemId = id, Status = status, IsHistorical = true });

        // Act
        var result = await ApprovePeriodAsync(kit, _monday1, _sunday1);

        // Assert
        Assert.Null(result.Code);
        await AssertHeldAsync(kit, "e1", result.Approval.ItemId, TimeEntryApprovalState.Posted);
    }

    [Fact]
    public async Task FirstWeek_IsNotRecalled_WhileTheTwoWeeksSubmittedAfterItCoverIt()
    {
        // Arrange: the first week is approved and billed, then the two weeks are submitted with the second week only.
        await using var kit = await CreateAsync(twoWeeks: true);
        await AddBothAsync(kit);
        var first = await ApprovePeriodAsync(kit, _monday1, _sunday1);
        var both = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Act
        var refused = await kit.RecallAsync(first.Approval.ItemId);

        // Assert: the first week's time stays approved, so it can still be corrected by a reversal.
        Assert.Equal(TimeApprovalErrors.CoveredByLaterPeriod, refused.Code);
        await AssertHeldAsync(kit, "e1", first.Approval.ItemId, TimeEntryApprovalState.Posted);
        Assert.Single(await kit.ItemsAsync());

        // Act: the later period is taken back first.
        var later = await kit.RecallAsync(both.Approval.ItemId);
        var earlier = await kit.RecallAsync(first.Approval.ItemId);

        // Assert
        Assert.True(later.Succeeded, string.Join(" ", later.Errors));
        Assert.True(earlier.Succeeded, string.Join(" ", earlier.Errors));
        await AssertHeldAsync(kit, "e1", null, TimeEntryApprovalState.Open);
        Assert.Empty(await kit.ItemsAsync());
    }

    [Fact]
    public async Task TwoWeeks_ApproveOnlyWhatTheyWereSubmittedWith_WhenTheFirstWeekIsSentBackMeanwhile()
    {
        // Arrange: the first week waits for its approvers, then the two weeks are submitted with the second week only.
        var schedule = new SwitchedTwoWeeks();
        await using var kit = await CreateAsync(schedule: schedule);
        await AddBothAsync(kit);
        var first = await kit.SubmitAsync(new DateOnly(2026, 12, 1));
        schedule.Enabled = true;
        var both = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Act: the first week is sent back, then the two weeks are approved.
        var rejected = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>()
            .RejectAsync(first.Approval.ItemId, "manager", "Wrong ticket.", TestContext.Current.CancellationToken));
        var approved = await kit.ApproveAsync(both.Approval.ItemId);

        // Assert: the time sent back is neither approved nor billed by the other period.
        Assert.True(rejected.Succeeded, string.Join(" ", rejected.Errors));
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal((30, 30), (approved.Approval.TotalMinutes, approved.Approval.BillableMinutes));
        await AssertHeldAsync(kit, "e1", null, TimeEntryApprovalState.Open);
        await AssertHeldAsync(kit, "e2", both.Approval.ItemId, TimeEntryApprovalState.Posted);
        Assert.Equal("e2", Assert.Single(await kit.ItemsAsync()).SourceId);

        // Its page lists what it approved only.
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>()
            .FindByIdAsync(both.Approval.ItemId, TestContext.Current.CancellationToken), commit: false);
        var (_, minutes, _) = await kit.Harness.RunAsync(services => services.GetRequiredService<TimeApprovalPeriodReader>()
            .ReadAsync(TimeApprovalKit.UserId, _monday1, _sunday2, stored.TimeZoneId, stored, TestContext.Current.CancellationToken));
        Assert.Equal(30, minutes);
    }

    [Fact]
    public async Task TwoWeeks_ApproveAPieceCutFromTheFirstWeeksTime_BeforeTheyWereSubmitted()
    {
        // Arrange: the first week's entry is approved; the piece of it that runs into the second week is its own entry.
        await using var kit = await CreateAsync(twoWeeks: true);
        await kit.AddAsync("e1", _week1, 60, source: "Ticket:t-1");
        await ApprovePeriodAsync(kit, _monday1, _sunday1);
        await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry
            {
                ItemId = "e2",
                OriginId = "e1",
                UserId = TimeApprovalKit.UserId,
                UserName = "Ana",
                StageId = kit.Billable.ItemId,
                StartUtc = _week2,
                EndUtc = _week2.AddMinutes(30),
                Source = TimeTrackerConstants.Sources.Ticket,
                SourceRef = "Ticket:t-1",
            },
            "manager",
            "Logged after the fact.",
            TestContext.Current.CancellationToken));
        var both = await kit.SubmitAsync(new DateOnly(2026, 12, 1));

        // Act
        var approved = await kit.ApproveAsync(both.Approval.ItemId);

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal(30, approved.Approval.TotalMinutes);
        await AssertHeldAsync(kit, "e2", both.Approval.ItemId, TimeEntryApprovalState.Posted);
    }

    private static async Task AddBothAsync(TimeApprovalKit kit)
    {
        await kit.AddAsync("e1", _week1, 60, source: "Ticket:t-1");
        await kit.AddAsync("e2", _week2, 30, source: "Ticket:t-1");
    }

    private static Task<TimeApprovalResult> ApprovePeriodAsync(TimeApprovalKit kit, DateOnly start, DateOnly end)
        => kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>()
            .ApprovePeriodAsync(TimeApprovalKit.UserId, start, end, TimeApprovalSources.Timesheet, "supervisor", TestContext.Current.CancellationToken));

    private static async Task AssertHeldAsync(TimeApprovalKit kit, string entryId, string approvalId, TimeEntryApprovalState state)
    {
        var entry = await kit.EntryAsync(entryId);

        Assert.Equal((approvalId, state), (entry.ApprovalId, entry.ApprovalState));
    }

    private static Task<TimeApprovalKit> CreateAsync(bool twoWeeks = false, ITimeApprovalPeriodProvider schedule = null)
        => TimeApprovalKit.CreateAsync(configure: services =>
        {
            services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>();

            if (twoWeeks || schedule is not null)
            {
                services.AddSingleton(schedule ?? new TwoWeeks());
            }
        });

    // A pay schedule of two weeks.
    private sealed class TwoWeeks : ITimeApprovalPeriodProvider
    {
        public int Order => -1;

        public Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default)
            => Task.FromResult(new TimeApprovalWindow(_monday1, _sunday2));
    }

    // A pay schedule of two weeks the person is put on later.
    private sealed class SwitchedTwoWeeks : ITimeApprovalPeriodProvider
    {
        public bool Enabled { get; set; }

        public int Order => -1;

        public Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default)
            => Task.FromResult(Enabled ? new TimeApprovalWindow(_monday1, _sunday2) : null);
    }
}
