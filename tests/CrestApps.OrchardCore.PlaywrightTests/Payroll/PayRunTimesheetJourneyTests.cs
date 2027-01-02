using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A pay run while somebody's time sheet is late: calculating it says who and why, and entering 0 hours for that person
/// lets the run go on for the others.
/// </summary>
public sealed class PayRunTimesheetJourneyTests
{
    private const string LateIssue = "Sam Rivera: The time sheet has not been handed in.";

    private static readonly DateOnly _periodStart = new(2026, 11, 1);

    private readonly SiteFixture _site;

    public PayRunTimesheetJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SeesWhoseTimesheetIsLate_AndGoesOnWithTheOthers(string viewportName)
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.Payroll, WorkforceConstants.Features.TimeClock);
        var run = await AddRunAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync($"Admin/payroll/pay-runs/{run}");

        // Pay is private, so the page asks for the password first.
        await page.Page.GetByLabel("Your password").FillAsync(TestSiteLogin.Password);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();

        // Act and assert: the late time sheet stops the run.
        var late = page.Page.GetByRole(AriaRole.Listitem).Filter(new() { HasText = LateIssue });

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Calculate", Exact = true }).ClickAsync();
        await Assertions.Expect(late).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Lee Park: ")).ToHaveCountAsync(0);
        await AssertPageAsync("pay-run-late-time-sheet", page);

        // It is paid in a later run, and no longer stops this one.
        await page.Page.GetByLabel("Person", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "Sam Rivera" });
        await page.Page.GetByLabel("Pay code", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await page.Page.GetByLabel("Hours", new() { Exact = true }).FillAsync("0");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The input has been added.")).ToBeVisibleAsync();
        await Assertions.Expect(late).ToHaveCountAsync(0);
        await AssertPageAsync("pay-run-without-late-time-sheet", page);
    }

    private static async Task AssertPageAsync(string name, SitePage page)
    {
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private Task<string> AddRunAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = (await employers.GetAllAsync()).FirstOrDefault();

            if (employer is null)
            {
                employer = await employers.NewAsync();
                employer.Name = "Contoso";
                employer.Currency = "USD";
                await employers.CreateAsync(employer);
            }

            var schedules = services.GetRequiredService<IPayScheduleManager>();
            var schedule = await schedules.NewAsync();

            schedule.Name = "Every two weeks";
            await schedules.CreateAsync(schedule);

            await AddWorkerAsync(services, "Lee Park", employer.ItemId, schedule.ItemId, TimesheetStatus.Locked);
            await AddWorkerAsync(services, "Sam Rivera", employer.ItemId, schedule.ItemId, TimesheetStatus.Open);

            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.NewAsync();

            run.EmployerId = employer.ItemId;
            run.PayScheduleId = schedule.ItemId;
            run.PeriodStart = _periodStart;
            run.PeriodEnd = _periodStart.AddDays(13);
            run.PayDate = _periodStart.AddDays(19);
            await runs.CreateAsync(run);

            return run.ItemId;
        });

    private static async Task AddWorkerAsync(IServiceProvider services, string name, string employerId, string scheduleId, TimesheetStatus status)
    {
        var staff = services.GetRequiredService<IStaffMemberManager>();
        var worker = await staff.NewAsync();

        worker.DisplayName = name;
        worker.Put(new StaffPayRates { Rates = [new StaffPayRate { EffectiveFrom = new DateOnly(2020, 1, 1), HourlyRate = 20 }] });
        await staff.CreateAsync(worker);

        var profiles = services.GetRequiredService<IPayProfileManager>();
        var profile = await profiles.NewAsync();

        profile.StaffMemberId = worker.ItemId;
        profile.EmployerId = employerId;
        profile.PayScheduleId = scheduleId;
        profile.Distribution = [new NetPayRow { Method = NetPayMethod.Check, Split = NetPaySplit.Remainder }];
        await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123456789");
        await profiles.CreateAsync(profile);

        await services.GetRequiredService<ISession>().SaveAsync(new Timesheet
        {
            ItemId = UniqueId.GenerateId(),
            WorkerId = worker.ItemId,
            PeriodStart = _periodStart,
            PeriodEnd = _periodStart.AddDays(13),
            Status = status,
            Lines = [new TimesheetLine { Date = _periodStart.AddDays(1), Hours = 8 }],
        }, false, WorkforceConstants.CollectionName);
    }
}
