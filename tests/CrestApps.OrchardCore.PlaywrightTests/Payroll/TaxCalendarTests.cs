using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A payroll's federal taxes are on the calendar on the day their deposit is due; Liabilities records the deposit from the
/// period's row, and the calendar no longer asks for it.
/// </summary>
public sealed class TaxCalendarTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public TaxCalendarTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheTaxesOfAPayRun_AreOnTheCalendarUntilTheirDepositIsRecorded(string viewportName)
    {
        // Arrange: pay of a month for each width, with 3,000 of income tax withheld.
        await using var page = await _payroll.OpenAsync(viewportName);
        var name = "Ada Moreno " + viewportName;
        var payDate = new DateOnly(2027, viewportName == "desktop" ? 5 : 8, 3);
        var amount = 3000m.ToString("N2", CultureInfo.InvariantCulture);

        // By the 15th of the next month, a Tuesday and a Wednesday.
        var due = new DateOnly(2027, payDate.Month + 1, 15);

        await _payroll.InTenantAsync(async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();

            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id == CalendarsConstants.Features.Calendars), force: true);
        });
        await _payroll.AddStatementAsync(await _payroll.AddPersonAsync(name), name, payDate, 20_000, new PayStatementLine
        {
            Type = PayLineType.Tax,
            TaxCode = UnitedStatesTaxCodes.IncomeTax,
            TaxCategory = IncomeTaxCategories.IncomeTax,
            Jurisdiction = "US",
            Payer = PayLinePayer.Employee,
            TaxableWages = 20_000,
            Amount = 3000,
        });

        // Act and assert: the deposit is on the calendar.
        var calendar = $"Admin/calendar?view=agenda&date={due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        await page.GotoAsync(calendar);

        var entry = page.Page.GetByRole(AriaRole.Button, new() { Name = "Deposit US withholding: " + amount });

        await Assertions.Expect(entry).ToBeVisibleAsync();
        await CheckAsync(page, "payroll-tax-calendar");

        await page.GotoPrivateAsync("Admin/payroll/liabilities?year=2027");

        var row = page.Page.Locator("[data-list-management] .item").Filter(new() { HasText = due.ToString("d", CultureInfo.InvariantCulture) });

        await Assertions.Expect(row).ToContainTextAsync(amount);
        await CheckAsync(page, "payroll-tax-liabilities");
        await row.GetByRole(AriaRole.Link, new() { Name = "Record a deposit" }).ClickAsync();

        var form = page.Page.Locator("#record-deposit");

        await Assertions.Expect(form.GetByLabel("Amount")).ToHaveValueAsync("3000.00");
        await form.GetByLabel("Confirmation number").FillAsync("EFT-" + viewportName);
        await form.GetByRole(AriaRole.Button, new() { Name = "Record", Exact = true }).ClickAsync();

        await Assertions.Expect(page.Page.Locator("[data-list-management] .item").Filter(new() { HasText = "EFT-" + viewportName })).ToHaveCountAsync(1);
        await CheckAsync(page, "payroll-tax-liabilities-deposited");

        // Paid: the calendar shows nothing of it.
        await page.Page.RunAndWaitForResponseAsync(() => page.GotoAsync(calendar), new Regex("/calendars/occurrences"));
        await Assertions.Expect(entry).ToHaveCountAsync(0);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
