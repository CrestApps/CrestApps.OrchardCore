using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A person hired in California is on the list of new hires with the day the state wants the report by; once reported on
/// the state's site, they are marked as reported.
/// </summary>
public sealed class NewHiresTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public NewHiresTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AHire_IsListedWithTheStatesDay_AndMarkedAsReported(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);
        var name = "Noor Haddad " + viewportName;
        var profile = await _payroll.AddPersonAsync(name);
        var hiredOn = _payroll.Today.AddDays(-5);
        var english = CultureInfo.GetCultureInfo("en-US");

        await _payroll.InTenantAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var person = await staff.FindByIdAsync(profile.StaffMemberId);

            person.HireDate = hiredOn;
            await staff.UpdateAsync(person);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var stored = await profiles.FindByIdAsync(profile.ItemId);

            stored.UnemploymentJurisdiction = "US-CA";
            await profiles.UpdateAsync(stored);
        });

        // Act
        await page.GotoAsync("Admin/payroll/new-hires");

        var row = page.Page.Locator("[data-list-management] .item").Filter(new() { HasText = name });

        await Assertions.Expect(row).ToContainTextAsync("Report by " + hiredOn.AddDays(20).ToString("d", english));
        await CheckAsync(page, "payroll-new-hires");
        await row.GetByRole(AriaRole.Link, new() { Name = "Open", Exact = true }).ClickAsync();

        // The page has what the state asks for, with the end of the tax ID only.
        await Assertions.Expect(page.Page.Locator("dl")).ToContainTextAsync("12-3456789");
        await Assertions.Expect(page.Page.Locator("dl")).Not.ToContainTextAsync("123456789");
        await CheckAsync(page, "payroll-new-hire");
        await page.Page.GetByLabel("Confirmation number").FillAsync("NER-1");
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Mark as reported" }).ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync(new Regex("/payroll/new-hires"));
        await Assertions.Expect(row).ToContainTextAsync("Reported " + _payroll.Today.ToString("d", english));
        await CheckAsync(page, "payroll-new-hires-reported");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
