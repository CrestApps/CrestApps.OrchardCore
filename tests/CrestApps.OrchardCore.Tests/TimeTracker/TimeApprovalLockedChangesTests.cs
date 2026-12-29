using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// The decisions of a period of time: a timesheet approved in Workforce leaves a period that waits for its approval
/// request to its approvers, and a decision made on a copy read before another decision never overwrites it.
/// </summary>
public sealed class TimeApprovalLockedChangesTests
{
    // Tuesday 1 December 2026, 9:00 in New York; its week is Monday 30 November to Sunday 6 December.
    private static readonly DateTime _nine = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _tuesday = new(2026, 12, 1);
    private static readonly DateOnly _monday = new(2026, 11, 30);

    [Fact]
    public async Task TimesheetApproval_OfAPeriodWithAPendingRequest_LeavesItToItsApprovers()
    {
        // Arrange: Ana submitted her week, so its request waits for the policy's stages.
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60, source: "Ticket:t-1");
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act: a supervisor approves her timesheet of the same week in Workforce.
        var notifier = await ApproveTimesheetAsync(kit);
        var approval = await kit.FindAsync(_monday);
        var entry = await kit.EntryAsync("e1");

        // Assert: the supervisor is told, and nothing is decided, posted or withdrawn.
        Assert.Equal(NotifyType.Warning, Assert.Single(notifier.Entries).Type);
        Assert.Equal((TimeApprovalStatus.Submitted, submitted.Approval.ApprovalRequestId), (approval.Status, approval.ApprovalRequestId));
        Assert.Null(approval.ApprovedThrough);
        Assert.Null(approval.DecidedBy);
        Assert.Equal((approval.ItemId, TimeEntryApprovalState.Submitted), (entry.ApprovalId, entry.ApprovalState));
        Assert.Empty(await kit.ItemsAsync());
        Mock.Get(kit.Harness.Services.GetRequiredService<IApprovalService>())
            .Verify(service => service.CancelAsync(It.IsAny<ApprovalRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApprovePeriod_WithAPendingRequest_SaysWhy()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        await kit.SubmitAsync(_tuesday);

        // Act
        var result = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>()
            .ApprovePeriodAsync(TimeApprovalKit.UserId, _monday, _monday.AddDays(6), TimeApprovalSources.Timesheet, "supervisor", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TimeApprovalErrors.RequestPending, result.Code);
        Assert.Single(result.Errors);
        Assert.Equal(TimeApprovalStatus.Submitted, result.Approval.Status);
    }

    [Fact]
    public async Task TimesheetApproval_AfterTheRequestIsRecalled_ApprovesThePeriod()
    {
        // Arrange: Ana took her week back, so no request waits for it.
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60, source: "Ticket:t-1");
        var submitted = await kit.SubmitAsync(_tuesday);
        await kit.RecallAsync(submitted.Approval.ItemId);

        // Act
        var notifier = await ApproveTimesheetAsync(kit);
        var approval = await kit.FindAsync(_monday);

        // Assert
        Assert.Empty(notifier.Entries);
        Assert.Equal((TimeApprovalStatus.Posted, TimeApprovalSources.Timesheet), (approval.Status, approval.ApprovedThrough));
    }

    [Fact]
    public async Task Approve_OnACopyReadBeforeARejection_LeavesTheRejection()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act: this unit of work read the period, another sent it back, then this one approves it.
        var approved = await AfterAsync(
            kit,
            submitted.Approval.ItemId,
            others => others.RejectAsync(submitted.Approval.ItemId, "manager", "Split the ticket time.", TestContext.Current.CancellationToken),
            service => service.ApproveAsync(submitted.Approval.ItemId, "lead", null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TimeApprovalErrors.NotOpen, approved.Code);
        await AssertOpenTimeAsync(kit, TimeApprovalStatus.Rejected);
    }

    [Fact]
    public async Task Approve_OnACopyReadBeforeARecall_LeavesThePeriodOpen()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var approved = await AfterAsync(
            kit,
            submitted.Approval.ItemId,
            others => others.RecallAsync(submitted.Approval.ItemId, TimeApprovalKit.UserId, null, TestContext.Current.CancellationToken),
            service => service.ApproveAsync(submitted.Approval.ItemId, "lead", null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TimeApprovalErrors.NotOpen, approved.Code);
        await AssertOpenTimeAsync(kit, TimeApprovalStatus.Open);
    }

    [Fact]
    public async Task Reject_OnACopyReadBeforeAnApproval_LeavesTheApproval()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var rejected = await AfterAsync(
            kit,
            submitted.Approval.ItemId,
            others => others.ApproveAsync(submitted.Approval.ItemId, "manager", null, TestContext.Current.CancellationToken),
            service => service.RejectAsync(submitted.Approval.ItemId, "lead", "Too late.", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TimeApprovalErrors.NotOpen, rejected.Code);
        await AssertPostedTimeAsync(kit);
    }

    [Fact]
    public async Task Recall_OfAPeriodSeenAsSubmitted_NeverTakesBackAnApprovalMadeSince()
    {
        // Arrange: its person may recall a submitted period, but only an approver takes approved time back.
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var recalled = await AfterAsync(
            kit,
            submitted.Approval.ItemId,
            others => others.ApproveAsync(submitted.Approval.ItemId, "manager", null, TestContext.Current.CancellationToken),
            service => service.RecallAsync(submitted.Approval.ItemId, TimeApprovalKit.UserId, null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TimeApprovalErrors.AlreadyApproved, recalled.Code);
        await AssertPostedTimeAsync(kit);
    }

    [Fact]
    public async Task Recall_WithTimeReadBeforeThePosting_WithdrawsItsCharges()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act: this unit of work listed the time before another approved and posted it.
        var recalled = await kit.Harness.RunAsync(async services =>
        {
            Assert.Single(await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [TimeApprovalKit.UserId] }, TestContext.Current.CancellationToken));
            Assert.True((await kit.ApproveAsync(submitted.Approval.ItemId)).Succeeded);

            return await services.GetRequiredService<ITimeApprovalService>().RecallAsync(submitted.Approval.ItemId, "manager", "Correction.", TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.True(recalled.Succeeded, string.Join(" ", recalled.Errors));
        Assert.Empty(await kit.ItemsAsync());
        await AssertOpenTimeAsync(kit, TimeApprovalStatus.Open);
    }

    [Fact]
    public async Task Recall_WhileTheRequestIsBeingDecided_ChangesNothing()
    {
        // Arrange: Approvals can't withdraw the request, since someone is deciding it.
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);
        Mock.Get(kit.Harness.Services.GetRequiredService<IApprovalService>())
            .Setup(service => service.CancelAsync(It.IsAny<ApprovalRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var recalled = await kit.RecallAsync(submitted.Approval.ItemId);
        var approval = await kit.FindAsync(_monday);

        // Assert
        Assert.Equal(TimeApprovalErrors.Busy, recalled.Code);
        Assert.Equal(TimeApprovalStatus.Submitted, approval.Status);
        Assert.DoesNotContain(approval.History, change => change.Action == TimeApprovalActions.Recalled);
    }

    [Fact]
    public async Task ApproveRejectAndRecall_AtOnce_LeaveOneResult()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);
        var id = submitted.Approval.ItemId;

        // Act: each reads the period first, as its page does, then decides in its own unit of work.
        var results = await Task.WhenAll(
            Decide(service => service.ApproveAsync(id, "manager", null, TestContext.Current.CancellationToken)),
            Decide(service => service.RejectAsync(id, "lead", "No.", TestContext.Current.CancellationToken)),
            Decide(service => service.RecallAsync(id, TimeApprovalKit.UserId, null, TestContext.Current.CancellationToken)));
        var approval = await kit.FindAsync(_monday);

        // Assert: one decision, in the history once, and the time and its charges follow it.
        Assert.Single(results, result => result.Succeeded);
        Assert.Single(approval.History, change => change.Action is TimeApprovalActions.Approved or TimeApprovalActions.Rejected or TimeApprovalActions.Recalled);

        if (approval.Status == TimeApprovalStatus.Posted)
        {
            await AssertPostedTimeAsync(kit);
        }
        else
        {
            await AssertOpenTimeAsync(kit, approval.Status);
        }

        Task<TimeApprovalResult> Decide(Func<ITimeApprovalService, Task<TimeApprovalResult>> decide)
            => Task.Run(() => kit.Harness.RunAsync(async services =>
            {
                var service = services.GetRequiredService<ITimeApprovalService>();

                Assert.NotNull(await service.FindByIdAsync(id, TestContext.Current.CancellationToken));

                return await decide(service);
            }), TestContext.Current.CancellationToken);
    }

    private static Task<TimeApprovalKit> CreateAsync()
        => TimeApprovalKit.CreateAsync(configure: services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>());

    // Reads the period, lets another unit of work change it, then changes it on what the first one read.
    private static Task<TimeApprovalResult> AfterAsync(TimeApprovalKit kit, string approvalId, Func<ITimeApprovalService, Task<TimeApprovalResult>> first, Func<ITimeApprovalService, Task<TimeApprovalResult>> then)
        => kit.Harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<ITimeApprovalService>();

            Assert.Equal(TimeApprovalStatus.Submitted, (await service.FindByIdAsync(approvalId, TestContext.Current.CancellationToken)).Status);

            var other = await kit.Harness.RunAsync(others => first(others.GetRequiredService<ITimeApprovalService>()));

            Assert.True(other.Succeeded, string.Join(" ", other.Errors));

            return await then(service);
        });

    // Approves Ana's timesheet of the week on a page, and gives what the page tells the supervisor.
    private static async Task<RecordingNotifier> ApproveTimesheetAsync(TimeApprovalKit kit)
    {
        var notifier = new RecordingNotifier();

        await kit.Harness.RunAsync(services => new WorkforceTimesheetApprovalObserver(
                services.GetRequiredService<IStaffMemberManager>(),
                services.GetRequiredService<ITimeApprovalService>(),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                notifier,
                NullLogger<WorkforceTimesheetApprovalObserver>.Instance,
                new EchoHtmlLocalizer<WorkforceTimesheetApprovalObserver>())
            .ApprovedAsync(new Timesheet { ItemId = "ts-1", WorkerId = TimeApprovalKit.StaffMemberId, PeriodStart = _monday, PeriodEnd = _monday.AddDays(6) }, "supervisor", TestContext.Current.CancellationToken));

        return notifier;
    }

    private static async Task AssertOpenTimeAsync(TimeApprovalKit kit, TimeApprovalStatus status)
    {
        var approval = await kit.FindAsync(_monday);
        var entry = await kit.EntryAsync("e1");

        Assert.Equal(status, approval.Status);
        Assert.Equal((null, TimeEntryApprovalState.Open), (entry.ApprovalId, entry.ApprovalState));
        Assert.Empty(await kit.ItemsAsync());
    }

    private static async Task AssertPostedTimeAsync(TimeApprovalKit kit)
    {
        var approval = await kit.FindAsync(_monday);
        var entry = await kit.EntryAsync("e1");

        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Equal((approval.ItemId, TimeEntryApprovalState.Posted), (entry.ApprovalId, entry.ApprovalState));
        Assert.Equal("e1", Assert.Single(await kit.ItemsAsync()).SourceId);
    }
}
