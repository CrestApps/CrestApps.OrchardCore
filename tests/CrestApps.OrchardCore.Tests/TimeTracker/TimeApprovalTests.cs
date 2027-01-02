using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// WP08-T02 and T03: a person's period (Monday to Sunday in their time zone) is submitted, which locks its time; recalled,
/// which unlocks it; approved time is corrected by a reversal; a day over 24 hours or time still running blocks the
/// submission; approving the Workforce timesheet approves the same period.
/// </summary>
public sealed class TimeApprovalTests
{
    // Tuesday 1 December 2026, 9:00 in New York; its week is Monday 30 November to Sunday 6 December.
    private static readonly DateTime _nine = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _tuesday = new(2026, 12, 1);
    private static readonly DateOnly _monday = new(2026, 11, 30);

    [Fact]
    public async Task Submit_Locks()
    {
        // Arrange
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        await kit.AddAsync("e2", _nine.AddHours(2), 30, billable: false);

        // Act
        var submitted = await kit.SubmitAsync(_tuesday);
        var edit = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync("e1", kit.Billable.ItemId, _nine, _nine.AddMinutes(45), null, "manager", "Shorter."));
        var add = await kit.AddAsync("e3", _nine.AddHours(4), 15);
        var entry = await kit.EntryAsync("e1");

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((TimeApprovalStatus.Submitted, _monday, new DateOnly(2026, 12, 6)), (submitted.Approval.Status, submitted.Approval.PeriodStart, submitted.Approval.PeriodEnd));
        Assert.Equal(new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc), submitted.Approval.PeriodStartUtc);
        Assert.Equal((90, 60), (submitted.Approval.TotalMinutes, submitted.Approval.BillableMinutes));
        Assert.Equal("req1", submitted.Approval.ApprovalRequestId);
        Assert.False(edit.Succeeded);
        Assert.Contains("submitted for approval", Assert.Single(edit.Errors), StringComparison.Ordinal);
        Assert.False(add.Succeeded);
        Assert.Equal((submitted.Approval.ItemId, TimeEntryApprovalState.Submitted), (entry.ApprovalId, entry.ApprovalState));
    }

    // Time on a record that isn't billed, such as a fixed-price project or a ticket marked no charge, isn't billable, as
    // when it is posted: on My Week, on the approval's page and in what the approver is asked.
    [Fact]
    public async Task BillableHours_LeaveOutTimeOnARecordThatIsNotBilled()
    {
        // Arrange
        var rule = new Mock<ITimeEntryBillingRule>();
        rule.Setup(value => value.IsBillableAsync(It.IsAny<TimeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync((TimeEntry entry, CancellationToken _) => entry.ItemId != "fixed");
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddSingleton(rule.Object));
        await kit.AddAsync("hourly", _nine, 60);
        await kit.AddAsync("fixed", _nine.AddHours(2), 120);
        await kit.AddAsync("internal", _nine.AddHours(5), 30, billable: false);

        // Act
        var (days, total, billable) = await kit.Harness.RunAsync(services => services.GetRequiredService<TimeApprovalPeriodReader>()
            .ReadAsync(TimeApprovalKit.UserId, _monday, _monday.AddDays(6), "America/New_York", cancellationToken: TestContext.Current.CancellationToken));
        var submitted = await kit.SubmitAsync(_tuesday);

        // Assert
        Assert.Equal((210, 60), (total, billable));
        Assert.Equal(["hourly"], days.SelectMany(day => day.Entries).Where(row => row.Billable).Select(row => row.Entry.ItemId));
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((210, 60), (submitted.Approval.TotalMinutes, submitted.Approval.BillableMinutes));
    }

    [Fact]
    public async Task Recall_Unlocks()
    {
        // Arrange
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var recalled = await kit.RecallAsync(submitted.Approval.ItemId);
        var again = await kit.RecallAsync(submitted.Approval.ItemId);
        var edit = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync("e1", kit.Billable.ItemId, _nine, _nine.AddMinutes(45), null, "manager", "Shorter."));
        var entry = await kit.EntryAsync("e1");

        // Assert
        Assert.True(recalled.Succeeded, string.Join(" ", recalled.Errors));
        Assert.Equal(TimeApprovalStatus.Open, recalled.Approval.Status);
        Assert.Equal(TimeApprovalErrors.NotApproved, again.Code);
        Assert.True(edit.Succeeded, string.Join(" ", edit.Errors));
        Assert.Equal((null, TimeEntryApprovalState.Open), (entry.ApprovalId, entry.ApprovalState));
    }

    [Fact]
    public async Task EditApproved_Reversal()
    {
        // Arrange: Ana's 60 minutes are approved and posted, then turn out to be 45.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60, source: "Ticket:t-1");
        var submitted = await kit.SubmitAsync(_tuesday);
        var approved = await kit.ApproveAsync(submitted.Approval.ItemId);

        // Act
        var edit = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync("e1", kit.Billable.ItemId, _nine, _nine.AddMinutes(45), null, "manager", "Shorter."));
        var reversed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().ReverseAsync(
            new TimeEntryReversal { EntryId = "e1", StageId = kit.Billable.ItemId, StartUtc = _nine, EndUtc = _nine.AddMinutes(45), Reason = "Left early." },
            Calendars.CalendarTestHarness.User("manager", TimeTrackerPermissions.ApproveTime.Name)));
        var approval = await kit.FindAsync(_monday);
        var item = Assert.Single(await kit.ItemsAsync());

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.False(edit.Succeeded);
        Assert.Contains("reversal", Assert.Single(edit.Errors), StringComparison.Ordinal);
        Assert.True(reversed.Succeeded, string.Join(" ", reversed.Errors));
        Assert.Equal(_nine.AddMinutes(45), reversed.Entry.EndUtc);
        Assert.Equal("Reversal: Left early.", Assert.Single(reversed.Entry.Changes).Reason);
        Assert.Equal(TimeEntryApprovalState.Posted, reversed.Entry.ApprovalState);
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Contains(approval.History, change => change.Action == TimeApprovalActions.Reversed && change.Note == "Left early.");
        Assert.Equal(45m / 60m, item.Quantity);
        Assert.Equal("e1", item.SourceId);
    }

    [Fact]
    public async Task Over24h_BlocksSubmit()
    {
        // Arrange: an entry of 25 hours, as when someone forgot to clock out.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 25 * 60);

        // Act
        var submitted = await kit.SubmitAsync(_tuesday);
        var approval = await kit.FindAsync(_monday);

        // Assert
        Assert.Equal(TimeApprovalErrors.OverDay, submitted.Code);
        Assert.Contains("more than 24 hours", Assert.Single(submitted.Errors), StringComparison.Ordinal);
        Assert.Null(approval);
    }

    [Fact]
    public async Task RunningTime_BlocksSubmit()
    {
        // Arrange
        await using var kit = await TimeApprovalKit.CreateAsync();
        kit.Now = _nine.AddHours(1);
        await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync(TimeApprovalKit.UserId, "Ana", kit.Billable.ItemId, TimeTrackerConstants.Sources.Self, "ana"));

        // Act
        var submitted = await kit.SubmitAsync(_tuesday);

        // Assert
        Assert.Equal(TimeApprovalErrors.OpenEntries, submitted.Code);
    }

    [Fact]
    public async Task Reject_Unlocks_AndCanBeSubmittedAgain()
    {
        // Arrange
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60);
        var submitted = await kit.SubmitAsync(_tuesday);

        // Act
        var rejected = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().RejectAsync(submitted.Approval.ItemId, "manager", "Split the ticket time."));
        var edit = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync("e1", kit.Billable.ItemId, _nine, _nine.AddMinutes(50), null, "ana", "Fixed."));
        var again = await kit.SubmitAsync(_tuesday);

        // Assert
        Assert.Equal(TimeApprovalStatus.Rejected, rejected.Approval.Status);
        Assert.True(edit.Succeeded, string.Join(" ", edit.Errors));
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
        Assert.Equal((TimeApprovalStatus.Submitted, 50, "req2"), (again.Approval.Status, again.Approval.TotalMinutes, again.Approval.ApprovalRequestId));
    }

    [Fact]
    public async Task Week_FollowsThePersonsTimeZone()
    {
        // Arrange: 23:30 on Sunday 6 December in Los Angeles is Monday in UTC.
        await using var kit = await TimeApprovalKit.CreateAsync("America/Los_Angeles");
        await kit.AddAsync("e1", new DateTime(2026, 12, 7, 7, 30, 0, DateTimeKind.Utc), 20);

        // Act
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 6));

        // Assert
        Assert.Equal((_monday, new DateOnly(2026, 12, 6), 20), (submitted.Approval.PeriodStart, submitted.Approval.PeriodEnd, submitted.Approval.TotalMinutes));
        Assert.Equal(new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc), submitted.Approval.PeriodStartUtc);
    }

    [Fact]
    public async Task WorkforceApproval_ApprovesTimeApproval()
    {
        // Arrange: Ana's timesheet for the week is approved in Workforce; she never submitted it in Time Tracker.
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.AddAsync("e1", _nine, 60, source: "Ticket:t-1");

        // Act
        await kit.Harness.RunAsync(services => new WorkforceTimesheetApprovalObserver(
                services.GetRequiredService<CrestApps.OrchardCore.Staff.Services.IStaffMemberManager>(),
                services.GetRequiredService<ITimeApprovalService>(),
                new Microsoft.AspNetCore.Http.HttpContextAccessor(),
                new CrestApps.OrchardCore.Tests.Doubles.RecordingNotifier(),
                NullLogger<WorkforceTimesheetApprovalObserver>.Instance,
                new CrestApps.OrchardCore.Tests.Doubles.EchoHtmlLocalizer<WorkforceTimesheetApprovalObserver>())
            .ApprovedAsync(new Timesheet { ItemId = "ts-1", WorkerId = TimeApprovalKit.StaffMemberId, PeriodStart = _monday, PeriodEnd = new DateOnly(2026, 12, 6) }, "supervisor"));
        var approval = await kit.FindAsync(_monday);
        var entry = await kit.EntryAsync("e1");

        // Assert
        Assert.NotNull(approval);
        Assert.Equal((TimeApprovalStatus.Posted, TimeApprovalSources.Timesheet, "supervisor"), (approval.Status, approval.ApprovedThrough, approval.DecidedBy));
        Assert.Equal((approval.ItemId, TimeEntryApprovalState.Posted), (entry.ApprovalId, entry.ApprovalState));
        Assert.Single(await kit.ItemsAsync());
    }

    [Fact]
    public async Task Scope_OwnAndReports_InTheDatabase()
    {
        // Arrange: approvals of Ana (who reports to Lee) and of Ben (who doesn't).
        await using var kit = await TimeApprovalKit.CreateAsync();
        await kit.Harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Core.Services.TimeApprovalStore>();

            foreach (var (id, user, staff) in new[] { ("ap-ana", "ana", "staff-ana"), ("ap-ben", "ben", "staff-ben"), ("ap-lee", "lee", "staff-lee") })
            {
                await store.CreateAsync(new TimeApproval { ItemId = id, UserId = user, StaffMemberId = staff, PeriodStart = _monday, PeriodEnd = _monday.AddDays(6), PeriodStartUtc = _nine, PeriodEndUtc = _nine.AddDays(7), Status = TimeApprovalStatus.Submitted });
            }
        });
        var staffManager = new Moq.Mock<CrestApps.OrchardCore.Staff.Services.IStaffMemberManager>();
        var hierarchy = new Moq.Mock<CrestApps.OrchardCore.Staff.Services.IStaffHierarchy>();

        staffManager.Setup(s => s.FindByUserIdAsync("lee", Moq.It.IsAny<CancellationToken>())).ReturnsAsync(new CrestApps.OrchardCore.Staff.Models.StaffMember { ItemId = "staff-lee", UserId = "lee" });
        hierarchy.Setup(h => h.GetReportsAsync("staff-lee", true, Moq.It.IsAny<CancellationToken>())).ReturnsAsync([new CrestApps.OrchardCore.Staff.Models.StaffMember { ItemId = "staff-ana", UserId = "ana" }]);

        // Act
        var (leeSees, everyoneSees, leeManagesAna, leeManagesBen) = await kit.Harness.RunAsync(async services =>
        {
            var access = new TimeApprovalAccessService(services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>(), staffManager.Object, hierarchy.Object);
            var store = services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Core.Services.TimeApprovalStore>();
            var lee = Calendars.CalendarTestHarness.User("lee", TimeTrackerPermissions.SubmitTime.Name);
            var admin = Calendars.CalendarTestHarness.User("admin", TimeTrackerPermissions.ViewTimeEntries.Name);
            var leeScope = await access.GetScopeAsync(lee);
            var adminScope = await access.GetScopeAsync(admin);
            var leeRows = await store.Query(leeScope).ListAsync();
            var adminRows = await store.Query(adminScope).ListAsync();

            return (
                leeRows.Select(row => row.ItemId).Order().ToList(),
                adminRows.Count,
                await access.CanManageAsync(lee, leeRows.Single(row => row.ItemId == "ap-ana")),
                await access.CanManageAsync(lee, adminRows.Single(row => row.ItemId == "ap-ben")));
        }, commit: false);

        // Assert
        Assert.Equal(["ap-ana", "ap-lee"], leeSees);
        Assert.Equal(3, everyoneSees);
        Assert.True(leeManagesAna);
        Assert.False(leeManagesBen);
    }

    [Fact]
    public async Task TimeApprovals_ExportThenImport_GiveIdenticalApprovals_WithoutDuplicates()
    {
        // Arrange
        await using var source = await TimeApprovalKit.CreateAsync();
        await using var target = await TimeApprovalKit.CreateAsync();
        await source.AddAsync("e1", _nine, 60);
        var submitted = await source.SubmitAsync(_tuesday);

        // Act
        var exported = await source.Harness.RunAsync(services => Doubles.RecipeRoundTrip.ExportAsync(
            new CrestApps.OrchardCore.TimeTracker.Approvals.Deployments.TimeApprovalsDeploymentSource(services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<TimeApproval>>()),
            new CrestApps.OrchardCore.TimeTracker.Approvals.Deployments.TimeApprovalsDeploymentStep()));
        var first = await target.Harness.RunAsync(services => Doubles.RecipeRoundTrip.RunAsync(new CrestApps.OrchardCore.TimeTracker.Approvals.Recipes.TimeApprovalsRecipeStep(services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<TimeApproval>>(), services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Core.Services.TimeApprovalStore>()), exported));
        var second = await target.Harness.RunAsync(services => Doubles.RecipeRoundTrip.RunAsync(new CrestApps.OrchardCore.TimeTracker.Approvals.Recipes.TimeApprovalsRecipeStep(services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<TimeApproval>>(), services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Core.Services.TimeApprovalStore>()), exported));
        var imported = await target.Harness.RunAsync(async services => (await services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<TimeApproval>>().GetAllAsync()).ToList(), commit: false);

        // Assert
        Assert.Equal(TimeTrackerConstants.ApprovalsRecipeStepName, exported["name"].GetValue<string>());
        Assert.Empty(first);
        Assert.Empty(second);

        var approval = Assert.Single(imported);

        Assert.Equal(
            (submitted.Approval.ItemId, TimeApprovalKit.UserId, _monday, TimeApprovalStatus.Submitted, submitted.Approval.PeriodStartUtc, "req1", 60),
            (approval.ItemId, approval.UserId, approval.PeriodStart, approval.Status, approval.PeriodStartUtc, approval.ApprovalRequestId, approval.TotalMinutes));
        Assert.Equal(TimeApprovalActions.Submitted, Assert.Single(approval.History).Action);
    }
}
