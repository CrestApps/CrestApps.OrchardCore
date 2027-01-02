using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A payment that was stopped and could not be made again can be tried again on the pay statement's page, although its pay
/// run is paid.
/// </summary>
public sealed class PayStatementReissueJourneyTests
{
    private readonly SiteFixture _site;

    public PayStatementReissueJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_TriesAPaymentAgain_ThatCouldNotBeMade(string viewportName)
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
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.Payroll);
        var statementId = await AddStatementAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync($"Admin/payroll/pay-runs/statements/{statementId}");

        // Pay is private, so the page asks for the password first.
        await page.Page.GetByLabel("Your password").FillAsync(TestSiteLogin.Password);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();

        // Act
        await Assertions.Expect(page.Page.GetByText("The printer is out.")).ToBeVisibleAsync();
        await page.ScreenshotAsync("pay-statement-payment-not-made");
        PageAssert.NoFindings("pay-statement-payment-not-made", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
        await page.Page.GetByLabel("Why it is paid again", new() { Exact = true }).FillAsync("The printer works again");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Pay again", Exact = true }).ClickAsync();

        // Assert: it was tried again; this site has no feature that pays by check, and the page says which one to turn on.
        await Assertions.Expect(page.Page.GetByText("Turn on 'Paychecks' to pay by check.").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("The printer is out.")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Button, new() { Name = "Pay again", Exact = true })).ToBeVisibleAsync();
    }

    private Task<string> AddStatementAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.NewAsync();

            employer.Name = "Contoso";
            employer.Currency = "USD";
            await employers.CreateAsync(employer);

            var schedules = services.GetRequiredService<IPayScheduleManager>();
            var schedule = await schedules.NewAsync();

            schedule.Name = "Every two weeks";
            await schedules.CreateAsync(schedule);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var employee = await staff.NewAsync();

            employee.DisplayName = "Lee Park";
            await staff.CreateAsync(employee);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = employee.ItemId;
            profile.EmployerId = employer.ItemId;
            profile.PayScheduleId = schedule.ItemId;
            await profiles.CreateAsync(profile);

            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.NewAsync();

            run.EmployerId = employer.ItemId;
            run.PayScheduleId = schedule.ItemId;
            run.PeriodStart = new DateOnly(2026, 11, 1);
            run.PeriodEnd = new DateOnly(2026, 11, 14);
            run.PayDate = new DateOnly(2026, 11, 20);
            run.Status = PayRunStatus.Paid;
            await runs.CreateAsync(run);

            var statement = new PayStatement
            {
                ItemId = UniqueId.GenerateId(),
                Number = "1001",
                RunId = run.ItemId,
                ProfileId = profile.ItemId,
                StaffMemberId = employee.ItemId,
                EmployerId = employer.ItemId,
                PayDate = run.PayDate,
                PeriodStart = run.PeriodStart,
                PeriodEnd = run.PeriodEnd,
                Currency = "USD",
                Gross = 1600m,
                Net = 1500m,
                Status = PayStatementStatus.Final,
                Payments = [new PayStatementPayment { Method = NetPayMethod.Check, Amount = 1500m, Attempt = 1, Problem = "The printer is out." }],
            };

            await services.GetRequiredService<PayStatementStore>().CreateAsync(statement);

            return statement.ItemId;
        });
}
