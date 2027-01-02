using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Settings;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Timesheets and time approvals of different lengths in the browser: a technician submits their time from My week, a
/// supervisor approves a timesheet of other days in Workforce, and the time an approver still has to decide stays with
/// them. The supervisor is told, and no time is posted or billed twice. Each test has a tenant of its own, as the length
/// of the periods is a setting of the site.
/// </summary>
public sealed class TimesheetOverlapWorkflowTests
{
    // The Remote support stage of the Professional Services recipe, in the Billable and Payable categories.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";
    private const string Waiting = "This time is submitted and waits for its approval request, so the request's approvers decide it.";

    // Orchard Core's notifications have a small close button, and its admin theme shows no first-level heading on a phone.
    private static readonly string[] _upstreamFindings = ["target-size: .oc-notify-toast-container button.btn-close", "one-h1: page: 0 visible h1 headings"];

    private readonly ProfessionalServicesSiteFixture _site;

    public TimesheetOverlapWorkflowTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TimesheetOfASecondWeek_WhileTwoWeeksWait_WarnsTheSupervisor_AndTheApproversPostItOnce(string viewportName)
    {
        // Arrange: time is submitted every two weeks, timesheets are weekly.
        var world = await WorldAsync(PayFrequency.Biweekly, PayFrequency.Weekly);
        var worker = await WorkerAsync(world, "tess");

        // Act: the technician submits both weeks, and the supervisor approves the timesheet of the second. One person has
        // the site open at a time.
        await SubmitOwnAsync(world, worker, world.SecondWeek, viewportName);

        (string Success, string Warning) approved;
        IReadOnlyList<string> ux, accessibility;
        string timesheet;

        await using (var supervisor = await OpenAsync(world, viewportName, TestSiteLogin.UserName))
        {
            approved = await ApproveTimesheetAsync(supervisor, worker, world.SecondWeek);
            ux = await supervisor.CheckUxAsync();
            accessibility = await supervisor.CheckAccessibilityAsync();
            await supervisor.ScreenshotAsync("Timesheet-over-waiting-time");
            timesheet = new Uri(supervisor.Page.Url).PathAndQuery;
            Assert.Empty(supervisor.Problems);
        }

        var waiting = await StateAsync(world, worker);

        // The technician can't open the timesheet's page, which approves it.
        int denied;
        string deniedPage;

        await using (var own = await OpenAsync(world, viewportName, worker.UserName))
        {
            denied = (await own.GotoAsync(timesheet)).Status;
            deniedPage = await own.Page.Locator("body").InnerTextAsync();
        }

        // The request is still there to decide, and posts the time once.
        await using (var approver = await OpenAsync(world, viewportName, TestSiteLogin.UserName))
        {
            await DecideAsync(approver, waiting.Approvals.Single(), "Approve", "Looks right.");
            Assert.Empty(approver.Problems);
        }

        var posted = await StateAsync(world, worker);

        // Assert
        Assert.Contains("The timesheet has been approved.", approved.Success, StringComparison.Ordinal);
        Assert.Contains($"The time of {worker.DisplayName} from ", approved.Warning, StringComparison.Ordinal);
        Assert.Contains(Waiting, approved.Warning, StringComparison.Ordinal);
        Assert.Empty(ux);
        Assert.DoesNotContain(accessibility, finding => !AccessibilityChecker.IsUpstream(finding, _upstreamFindings));
        Assert.Equal(TimeApprovalStatus.Submitted, waiting.Approvals.Single().Status);
        Assert.All(waiting.Entries, entry => Assert.Equal(TimeEntryApprovalState.Submitted, entry.ApprovalState));
        Assert.Empty(waiting.BilledEntryIds);
        Assert.InRange(denied, 400, 499);
        Assert.DoesNotContain(worker.DisplayName, deniedPage, StringComparison.Ordinal);
        Assert.Equal(TimeApprovalStatus.Posted, posted.Approvals.Single().Status);
        Assert.All(posted.Entries, entry => Assert.Equal(TimeEntryApprovalState.Posted, entry.ApprovalState));
        AssertBilledOnce(posted, posted.Entries);
    }

    [Fact]
    public async Task TimesheetOfAFirstWeek_ThenTwoWeeksSentBack_OpensTheOtherWeekOnly()
    {
        // Arrange
        var world = await WorldAsync(PayFrequency.Biweekly, PayFrequency.Weekly);
        var worker = await WorkerAsync(world, "tess");

        // Act: nothing waits yet, so the timesheet approves its week. The two weeks submitted after it are sent back.
        (string Success, string Warning) approved;

        await using (var supervisor = await OpenAsync(world, "desktop", TestSiteLogin.UserName))
        {
            approved = await ApproveTimesheetAsync(supervisor, worker, world.FirstWeek);
            Assert.Empty(supervisor.Problems);
        }

        await SubmitOwnAsync(world, worker, world.SecondWeek);
        var submitted = await StateAsync(world, worker);

        await using (var approver = await OpenAsync(world, "desktop", TestSiteLogin.UserName))
        {
            await DecideAsync(approver, submitted.Approvals.Single(approval => approval.Status == TimeApprovalStatus.Submitted), "Reject", "Add the ticket numbers.");
            Assert.Empty(approver.Problems);
        }

        string week;

        await using (var own = await OpenAsync(world, "desktop", worker.UserName))
        {
            await own.GotoAsync($"Admin/time/my/week?date={world.SecondWeek:yyyy-MM-dd}");
            week = await own.Page.Locator("body").InnerTextAsync();
            await own.ScreenshotAsync("My-week-sent-back");
            Assert.Empty(own.Problems);
        }

        var sentBack = await StateAsync(world, worker);

        // Assert
        Assert.Null(approved.Warning);
        Assert.Equal([TimeEntryApprovalState.Posted, TimeEntryApprovalState.Submitted], submitted.Entries.Select(entry => entry.ApprovalState));
        Assert.Equal([TimeEntryApprovalState.Posted, TimeEntryApprovalState.Open], sentBack.Entries.Select(entry => entry.ApprovalState));
        AssertBilledOnce(sentBack, [sentBack.Entries[0]]);
        Assert.Contains("Your time was sent back: Add the ticket numbers.", week, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoWeekTimesheet_OverWeeklyPeriods_TakesOnlyTimeNothingElseHolds()
    {
        // Arrange: time is submitted every week, timesheets are of two weeks.
        var world = await WorldAsync(PayFrequency.Weekly, PayFrequency.Biweekly);
        var waits = await WorkerAsync(world, "tess");
        var posted = await WorkerAsync(world, "omar");
        var closed = await WorkerAsync(world, "ines");

        await SubmitOwnAsync(world, waits, world.SecondWeek);
        await SubmitOwnAsync(world, posted, world.FirstWeek);
        await SubmitOwnAsync(world, closed, world.FirstWeek);

        await using var supervisor = await OpenAsync(world, "desktop", TestSiteLogin.UserName);
        await DecideAsync(supervisor, (await StateAsync(world, posted)).Approvals.Single(), "Approve", null);

        // A request that was pending on another site is imported as withdrawn, so nobody can decide it here.
        await _site.Host.InTenantAsync(world.Tenant, async services =>
        {
            var requests = services.GetRequiredService<IApprovalRequestManager>();
            var approval = (await StateAsync(services, closed)).Approvals.Single();
            var request = await requests.FindByIdAsync(approval.ApprovalRequestId, TestContext.Current.CancellationToken);

            request.Status = ApprovalStatus.Canceled;
            request.CancelReason = "Imported while pending";
            request.IsHistorical = true;
            await requests.UpdateAsync(request, null, TestContext.Current.CancellationToken);
        });

        // Act
        var overWaiting = await ApproveTimesheetAsync(supervisor, waits, world.FirstWeek);
        var overPosted = await ApproveTimesheetAsync(supervisor, posted, world.FirstWeek);
        await supervisor.ScreenshotAsync("Timesheet-over-posted-week");
        var overClosed = await ApproveTimesheetAsync(supervisor, closed, world.FirstWeek);

        // Assert: one submitted week keeps the whole timesheet from approving time.
        var waiting = await StateAsync(world, waits);
        Assert.Contains(Waiting, overWaiting.Warning, StringComparison.Ordinal);
        Assert.Equal([TimeEntryApprovalState.Open, TimeEntryApprovalState.Submitted], waiting.Entries.Select(entry => entry.ApprovalState));
        Assert.Empty(waiting.BilledEntryIds);

        // The posted week keeps its approval; the timesheet takes the other.
        var both = await StateAsync(world, posted);
        Assert.Null(overPosted.Warning);
        Assert.All(both.Entries, entry => Assert.Equal(TimeEntryApprovalState.Posted, entry.ApprovalState));
        Assert.NotEqual(both.Entries[0].ApprovalId, both.Entries[1].ApprovalId);
        AssertBilledOnce(both, both.Entries);

        // A closed request holds nothing.
        var released = await StateAsync(world, closed);
        Assert.Null(overClosed.Warning);
        Assert.All(released.Entries, entry => Assert.Equal(TimeEntryApprovalState.Posted, entry.ApprovalState));
        AssertBilledOnce(released, released.Entries);
        Assert.Empty(supervisor.Problems);
    }

    private static void AssertBilledOnce(State state, IEnumerable<TimeEntry> entries)
        => Assert.Equal(entries.Select(entry => entry.ItemId).Order(StringComparer.Ordinal), state.BilledEntryIds.Order(StringComparer.Ordinal));

    private async Task SubmitOwnAsync(World world, Worker worker, DateOnly day, string viewportName = "desktop")
    {
        await using var own = await OpenAsync(world, viewportName, worker.UserName);

        Assert.Contains("submitted for approval", await SubmitAsync(own, day), StringComparison.Ordinal);
        Assert.Empty(own.Problems);
    }

    private static async Task<string> SubmitAsync(SitePage page, DateOnly day)
    {
        await page.GotoAsync($"Admin/time/my/week?date={day:yyyy-MM-dd}");
        await page.Page.Locator(".action-bar-bottom button:has-text('Submit')").ClickAsync();

        return string.Join(" ", await MessagesAsync(page));
    }

    private static async Task<(string Success, string Warning)> ApproveTimesheetAsync(SitePage page, Worker worker, DateOnly day)
    {
        await page.GotoAsync($"Admin/workforce/timesheets/worker/{worker.StaffId}?date={day:yyyy-MM-dd}");
        await page.Page.Locator("form:has(input[name='decision'][value='Approve']) button").ClickAsync();

        var messages = await MessagesAsync(page);

        return (messages.Single(message => message.StartsWith("The timesheet", StringComparison.Ordinal)), messages.SingleOrDefault(message => !message.StartsWith("The timesheet", StringComparison.Ordinal)));
    }

    // What the site tells the person after a change.
    private static async Task<IReadOnlyList<string>> MessagesAsync(SitePage page)
    {
        await page.Page.WaitForFunctionAsync("() => { const all = [...document.querySelectorAll('.toast')]; return all.length > 0 && all.every(toast => getComputedStyle(toast).opacity === '1'); }");

        return await page.Page.Locator(".toast-body").AllInnerTextsAsync();
    }

    // From the time approval's page, as an approver would get there.
    private static async Task DecideAsync(SitePage page, TimeApproval approval, string decision, string note)
    {
        await page.GotoAsync("Admin/time/approvals/" + approval.ItemId);
        await page.Page.Locator(".action-bar-bottom a:has-text('Open request')").ClickAsync();
        await page.Page.Locator("textarea[name$='Note']").FillAsync(note ?? string.Empty);
        await page.Page.Locator($"button[name='decision'][value='{decision}']").ClickAsync();
        await MessagesAsync(page);
    }

    private async Task<SitePage> OpenAsync(World world, string viewportName, string userName)
    {
        var page = await SitePage.OpenAsync(_site.Browser, world.Tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(userName, TestSiteLogin.Password);

        return page;
    }

    private Task<State> StateAsync(World world, Worker worker)
        => _site.Host.InTenantAsync(world.Tenant, services => StateAsync(services, worker));

    private static async Task<State> StateAsync(IServiceProvider services, Worker worker)
    {
        var entries = await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [worker.UserId] }, TestContext.Current.CancellationToken);
        var approvals = await services.GetRequiredService<ICatalogManager<TimeApproval>>().GetAllAsync(TestContext.Current.CancellationToken);
        var items = await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken);

        return new State(
            [.. approvals.Where(approval => approval.UserId == worker.UserId)],
            [.. entries.OrderBy(entry => entry.StartUtc)],
            [.. items.Where(item => item.SourceType == TimeTrackerConstants.EntryRecordKind && entries.Any(entry => entry.ItemId == item.SourceId)).Select(item => item.SourceId)]);
    }

    // A site whose time approvals and timesheets have the given lengths, both counted from the same Monday, and the two
    // weeks before the current ones.
    private async Task<World> WorldAsync(PayFrequency approvals, PayFrequency timesheets)
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("This test sets its people, time and periods up through the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals, WorkforceConstants.Features.TimeClock, AgreementsConstants.Features.Agreements);

        return await _site.Host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var settings = await siteService.LoadSiteSettingsAsync();

            settings.Put(new ProfessionalServicesSettings { TimeApprovalPeriod = approvals });
            await siteService.UpdateSiteSettingsAsync(settings);

            var schedule = await AddAsync<IPayScheduleManager, PaySchedule>(services, schedule =>
            {
                schedule.Name = "Timesheets";
                schedule.Frequency = timesheets;
                schedule.AnchorDate = new DateOnly(2026, 1, 5);
                schedule.WeekStart = DayOfWeek.Monday;
            });
            var policy = await AddAsync<ITimeClockPolicyManager, TimeClockPolicy>(services, policy =>
            {
                policy.Name = "Service desk clock";
                policy.PayPeriodCalendarId = schedule.ItemId;
            });
            var team = await AddAsync<ITeamManager, Team>(services, team =>
            {
                team.Name = "Service desk";
                team.Kind = TeamKind.Team;
                team.TimeZoneId = "UTC";
                team.GetWorkforceSettings().TimeClockPolicyId = policy.ItemId;
            });
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var twoWeeks = new PaySchedule { Frequency = PayFrequency.Biweekly, AnchorDate = new DateOnly(2026, 1, 5) }.PeriodOn(today).Start.AddDays(-14);

            // Tuesdays, so no time zone moves the time to another week.
            return new World(tenant, team.ItemId, twoWeeks.AddDays(1), twoWeeks.AddDays(8));
        });
    }

    // A technician with an hour of ticket work in each of the two weeks, charged to a time and materials agreement.
    private Task<Worker> WorkerAsync(World world, string userName)
        => _site.Host.InTenantAsync(world.Tenant, async services =>
        {
            var userId = await OrchardTestHost.CreateUserAsync(services, userName, "Field Technician");
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var linked = await staff.FindByUserIdAsync(userId, TestContext.Current.CancellationToken);

            Assert.Null(linked);

            var member = await AddAsync<IStaffMemberManager, StaffMember>(services, member =>
            {
                member.DisplayName = char.ToUpperInvariant(userName[0]) + userName[1..] + " Technician";
                member.UserId = userId;
                member.TimeZoneId = "UTC";
                member.TeamMemberships.Add(new TeamMembership { TeamId = world.TeamId });
            });
            var agreement = await AddAsync<IAgreementManager, Agreement>(services, agreement =>
            {
                agreement.Name = "Support for " + userName;
                agreement.AccountId = "acc-" + userName;
                agreement.Kind = AgreementKinds.TimeAndMaterials;
                agreement.Currency = "USD";
                agreement.TimeZoneId = "UTC";
                agreement.Status = AgreementStatus.Active;
                agreement.StartDate = world.FirstWeek.AddDays(-30);
            });

            foreach (var day in new[] { world.FirstWeek, world.SecondWeek })
            {
                var added = await services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
                {
                    UserId = userId,
                    UserName = userName,
                    StageId = RemoteSupport,
                    StartUtc = day.ToDateTime(new TimeOnly(13, 0), DateTimeKind.Utc),
                    EndUtc = day.ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc),
                    Source = TimeTrackerConstants.Sources.Manager,
                    ChargedTo = new RecordRef(AgreementsConstants.RecordKind, agreement.ItemId),
                }, "admin", "Ticket work.", TestContext.Current.CancellationToken);

                Assert.True(added.Succeeded, string.Join(" ", added.Errors));
            }

            return new Worker(userId, userName, member.ItemId, member.DisplayName);
        });

    private static async Task<T> AddAsync<TManager, T>(IServiceProvider services, Action<T> configure)
        where TManager : ICatalogManager<T>
    {
        var manager = services.GetRequiredService<TManager>();
        var record = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        configure(record);

        var validation = await manager.ValidateAsync(record, TestContext.Current.CancellationToken);

        Assert.True(validation.Succeeded, string.Join("; ", validation.Errors.Select(error => error.ErrorMessage)));

        await manager.CreateAsync(record, TestContext.Current.CancellationToken);

        return record;
    }

    private sealed record World(TestTenant Tenant, string TeamId, DateOnly FirstWeek, DateOnly SecondWeek);

    private sealed record Worker(string UserId, string UserName, string StaffId, string DisplayName);

    private sealed record State(IReadOnlyList<TimeApproval> Approvals, IReadOnlyList<TimeEntry> Entries, IReadOnlyList<string> BilledEntryIds);
}
