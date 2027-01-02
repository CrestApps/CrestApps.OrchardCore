using System.Security.Claims;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PlaywrightTests.Dispatch;

/// <summary>
/// The technician app: a technician opens today's jobs, and may change an open one but not a finished one.
/// </summary>
public sealed class TechnicianAppJourneyTests
{
    private const string AppPath = "Admin/my-work/field";

    private readonly SiteFixture _site;

    public TechnicianAppJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TechnicianApp_ShowsAFinishedJob_ThatCantBeChanged(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its technician and jobs on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, DispatchConstants.Features.Dispatch, DispatchConstants.Features.Mobile, WorkforceConstants.Features.ShiftPlanning);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userName = "technician" + suffix;
        var finishedJob = "Finished boiler job " + suffix;
        var openJob = "Open boiler job " + suffix;
        var (teamId, workerId) = await CreateTechnicianAsync(userName);
        await PublishTodaysShiftAsync(teamId, workerId);

        await CreateJobAsync(finishedJob, workerId, finish: true);
        await CreateJobAsync(openJob, workerId, finish: false);

        await using var technician = await _site.OpenAsync(viewport, signedIn: false);
        await technician.SignInAsync(userName, TestSiteLogin.Password);

        // Act: open the finished job.
        var opened = await technician.GotoAsync(AppPath);
        Assert.True(opened?.Ok, $"{AppPath} answered {opened?.Status}.");

        await technician.Page.GetByText(finishedJob).ClickAsync();

        // Assert: what a finished job refuses can't be changed.
        await Assertions.Expect(technician.Page.Locator("#field-photo")).ToBeDisabledAsync();
        await Assertions.Expect(technician.Page.Locator("#field-signer")).ToBeDisabledAsync();
        await CheckAsync(technician, AppPath, "technician-app-finished-job");

        // An open job still takes photos and signatures.
        await technician.GotoAsync(AppPath);
        await technician.Page.GetByText(openJob).ClickAsync();
        await Assertions.Expect(technician.Page.Locator("#field-photo")).ToBeEnabledAsync();
        await Assertions.Expect(technician.Page.Locator("#field-signer")).ToBeEnabledAsync();
    }

    private Task<(string TeamId, string WorkerId)> CreateTechnicianAsync(string userName)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();
            var role = new Role { RoleName = userName + "Role" };
            await roles.CreateAsync(role);

            foreach (var permission in new[] { WorkforcePermissions.UseWorkforcePortal.Name, "AccessAdminPanel" })
            {
                await roles.AddClaimAsync(role, new Claim(Permission.ClaimType, permission));
            }

            var userId = await OrchardTestHost.CreateUserAsync(services, userName, role.RoleName);
            var teams = services.GetRequiredService<ITeamManager>();
            var team = await teams.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            team.Name = "Field " + userName;
            team.Kind = TeamKind.Team;
            team.TimeZoneId = "Etc/UTC";
            await teams.CreateAsync(team, TestContext.Current.CancellationToken);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var worker = await staff.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            worker.DisplayName = userName;
            worker.UserId = userId;
            worker.Capabilities.Add(DispatchConstants.TechnicianCapability);
            worker.TeamMemberships.Add(new TeamMembership { TeamId = team.ItemId });
            await staff.CreateAsync(worker, TestContext.Current.CancellationToken);

            return (team.ItemId, worker.ItemId);
        });

    // A technician is given visits only while on a published shift.
    private async Task PublishTodaysShiftAsync(string teamId, string workerId)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));

        var period = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var created = await services.GetRequiredService<ISchedulePlanningService>().CreatePeriodAsync(teamId, monday, 1, null, "dispatcher", TestContext.Current.CancellationToken);
            Assert.Empty(created.Errors);

            return created.Value;
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var saved = await services.GetRequiredService<ISchedulePlanningService>().SaveDraftShiftAsync(
                new DraftShift
                {
                    ScenarioId = period.PrimaryScenarioId,
                    WorkerId = workerId,
                    Date = today,
                    Start = today.ToDateTime(new TimeOnly(8, 0)),
                    End = today.ToDateTime(new TimeOnly(20, 0)),
                },
                "dispatcher",
                TestContext.Current.CancellationToken);
            Assert.Empty(saved.Errors);
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var published = await services.GetRequiredService<ISchedulePlanningService>().PublishAsync(period.ItemId, "dispatcher", TestContext.Current.CancellationToken);
            Assert.Empty(published.Errors);
        });
    }

    // A job of today, given to the technician, and finished by them when asked for.
    private async Task CreateJobAsync(string summary, string workerId, bool finish)
    {
        var workOrderId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var types = services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "Repair " + summary;
            type.DefaultDurationMinutes = 60;
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            var workOrders = services.GetRequiredService<WorkOrderService>();
            var workOrder = await workOrders.NewAsync(type.ItemId, TestContext.Current.CancellationToken);

            workOrder.Summary = summary;

            var created = await workOrders.CreateAsync(workOrder, "dispatcher", TestContext.Current.CancellationToken);
            Assert.Empty(created.Errors);

            return created.WorkOrder.ItemId;
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var dispatch = services.GetRequiredService<IDispatchService>();
            var visit = Assert.Single(await dispatch.ListForWorkOrderAsync(workOrderId, TestContext.Current.CancellationToken));
            var assigned = await dispatch.AssignAsync(visit.ItemId, new VisitAssignment { WorkerIds = [workerId], StartUtc = DateTime.UtcNow.Date.AddHours(finish ? 10 : 14) }, "dispatcher", TestContext.Current.CancellationToken);

            Assert.Empty(assigned.Errors);
        });

        if (!finish)
        {
            return;
        }

        foreach (var status in new[] { VisitStatus.EnRoute, VisitStatus.OnSite, VisitStatus.Completed })
        {
            await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var dispatch = services.GetRequiredService<IDispatchService>();
                var visit = Assert.Single(await dispatch.ListForWorkOrderAsync(workOrderId, TestContext.Current.CancellationToken));
                var moved = await dispatch.ChangeStatusAsync(visit.ItemId, status, note: null, "technician", TestContext.Current.CancellationToken);

                Assert.Empty(moved.Errors);
            });
        }
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}
