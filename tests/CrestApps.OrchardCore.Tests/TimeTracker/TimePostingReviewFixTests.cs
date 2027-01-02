using CrestApps.Core;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// Review fixes of time posting: an entry under a minute never stops a period, time an invoice billed by hand isn't
/// billed again, time on a record that isn't billed (a ticket marked no charge) bills nothing, the rate scopes of the
/// work reach the rate request, nobody reverses their own approved time, and the people a time approval names (such as
/// a project manager) and their delegates may decide it.
/// </summary>
public sealed class TimePostingReviewFixTests
{
    // Tuesday 1 December 2026, 9:00 in New York.
    private static readonly DateTime _nine = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _tuesday = new(2026, 12, 1);

    [Fact]
    public async Task ZeroMinuteEntry_DoesNotStopThePeriod()
    {
        // Arrange: an hour, and an entry of 20 seconds (it rounds to no minute).
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var tiny = await AddSecondsAsync(kit, "e0", _nine.AddHours(3), 20);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);
        var item = Assert.Single(await kit.ItemsAsync());
        var entry = await kit.EntryAsync("e0");

        // Assert
        Assert.True(tiny.Succeeded, string.Join(" ", tiny.Errors));
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal(TimeApprovalStatus.Posted, (await kit.FindAsync(new DateOnly(2026, 11, 30))).Status);
        Assert.Equal("e1", item.SourceId);
        Assert.Equal(TimeEntryApprovalState.Posted, entry.ApprovalState);
    }

    [Fact]
    public async Task TimeBilledByHand_IsNotBilledAgainByPosting()
    {
        // Arrange: an hour put on an invoice by hand while its period was open.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        await kit.AddAsync("e2", _nine.AddHours(2), 30);
        var billed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetBilledAsync("e1", "inv-1", "line-1"));
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);
        var items = await kit.ItemsAsync();

        // Assert
        Assert.True(billed.Succeeded, string.Join(" ", billed.Errors));
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal("e2", Assert.Single(items).SourceId);
    }

    [Fact]
    public async Task SubmittedTime_CannotBeBilledByHand()
    {
        // Arrange: the period is submitted, so posting bills it.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        await kit.SubmitAsync(_tuesday);

        // Act
        var billed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetBilledAsync("e1", "inv-1", "line-1"));

        // Assert
        Assert.False(billed.Succeeded);
        Assert.Null((await kit.EntryAsync("e1")).BilledInvoiceId);
    }

    [Fact]
    public async Task TimeOnARecordThatIsNotBilled_BillsNothing()
    {
        // Arrange: ticket t-free is marked no charge; ticket t-paid is billed.
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddTimeEntryBillingRule<NoChargeTicket>());
        await kit.AddAsync("e1", _nine, 60, source: "Ticket:t-free");
        await kit.AddAsync("e2", _nine.AddHours(2), 30, source: "Ticket:t-paid");
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal("e2", Assert.Single(await kit.ItemsAsync()).SourceId);
    }

    [Fact]
    public async Task RateScopes_ReachTheRateRequest()
    {
        // Arrange: a scope that puts the work's project in the request, as Projects does for task time.
        var scope = new ProjectScope();
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddSingleton<ITimeEntryRateScope>(scope));
        await kit.AddAsync("e1", _nine, 60, source: "ProjectTask:task-1");
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);
        var snapshot = (await kit.EntryAsync("e1")).TryGet<RateSnapshot>(out var taken) ? taken : null;

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal(new CrestApps.OrchardCore.Records.RecordRef("Project", "prj-1"), scope.Request?.Project);
        Assert.NotNull(snapshot);
    }

    [Fact]
    public async Task Reverse_OwnApprovedTime_IsRefused()
    {
        // Arrange: Ana's approved hour; Ana may manage time entries.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);
        await kit.ApproveAsync(submitted.Approval.ItemId);

        // Act
        var reversed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().ReverseAsync(
            new TimeEntryReversal { EntryId = "e1", StageId = kit.Billable.ItemId, StartUtc = _nine, EndUtc = _nine.AddMinutes(30), Reason = "Mine." },
            CalendarTestHarness.User(TimeApprovalKit.UserId, TimeTrackerPermissions.ManageTimeEntries.Name, TimeTrackerPermissions.ApproveTime.Name)));
        var entry = await kit.EntryAsync("e1");

        // Assert
        Assert.False(reversed.Succeeded);
        Assert.Equal(_nine.AddMinutes(60), entry.EndUtc);
    }

    [Fact]
    public async Task Handler_LetsTheNamedApproverAndTheirDelegateDecide()
    {
        // Arrange: Ana's period names project manager pm-ann; pm-ann handed her approvals to del-dan; out-olga is
        // neither, and nobody here may approve everyone's time.
        var delegations = new Mock<IApprovalDelegationService>();
        delegations.Setup(service => service.ListForDelegateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string delegateId, string _, CancellationToken _) => delegateId == "del-dan"
                ? [new ApprovalDelegation { DelegatorUserId = "pm-ann", DelegateUserId = "del-dan" }]
                : []);
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddSingleton(delegations.Object));
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);
        var request = new ApprovalRequest
        {
            SubjectKind = "TimeApproval",
            SubjectId = submitted.Approval.ItemId,
            Stages = [new ApprovalStage { Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = "pm-ann" }] }],
        };

        // Act
        var access = await kit.Harness.RunAsync(async services =>
        {
            var handler = new TimeApprovalTypeHandler(
                services.GetRequiredService<TimeApprovalSubmission>(),
                new Lazy<ITimeApprovalService>(services.GetRequiredService<ITimeApprovalService>),
                new Lazy<ITimeApprovalAccessService>(services.GetRequiredService<ITimeApprovalAccessService>),
                new Lazy<IEnumerable<ITimeApprovalApproverSource>>(services.GetRequiredService<IEnumerable<ITimeApprovalApproverSource>>),
                Mock.Of<IStringLocalizer<TimeApprovalTypeHandler>>(),
                delegations: services.GetService<IApprovalDelegationService>());

            return (
                Manager: await handler.CanAccessAsync(request, CalendarTestHarness.User("pm-ann")),
                Delegate: await handler.CanAccessAsync(request, CalendarTestHarness.User("del-dan")),
                Other: await handler.CanAccessAsync(request, CalendarTestHarness.User("out-olga")));
        }, commit: false);

        // Assert
        Assert.True(access.Manager);
        Assert.True(access.Delegate);
        Assert.False(access.Other);
    }

    private static Task<TimeTrackerResult> AddSecondsAsync(TimeApprovalKit kit, string id, DateTime startUtc, int seconds)
        => kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
        {
            ItemId = id,
            UserId = TimeApprovalKit.UserId,
            UserName = "Ana",
            StageId = kit.Billable.ItemId,
            StartUtc = startUtc,
            EndUtc = startUtc.AddSeconds(seconds),
            Source = TimeTrackerConstants.Sources.Manager,
        }, "manager", "Logged after the fact."));

    private sealed class NoChargeTicket : ITimeEntryBillingRule
    {
        public Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default)
            => Task.FromResult(entry.SourceRef != "Ticket:t-free");
    }

    private sealed class ProjectScope : ITimeEntryRateScope
    {
        public RateRequest Request { get; private set; }

        public Task ApplyAsync(TimeEntry entry, RateRequest request, CancellationToken cancellationToken = default)
        {
            if (entry.SourceRef == "ProjectTask:task-1")
            {
                request.Project = new CrestApps.OrchardCore.Records.RecordRef("Project", "prj-1");
                Request = request;
            }

            return Task.CompletedTask;
        }
    }
}
