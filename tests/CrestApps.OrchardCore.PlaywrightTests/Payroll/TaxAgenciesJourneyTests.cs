using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Payroll › Management › Tax agencies and Tax holidays: the records the recipe adds when Payroll is turned on, found,
/// opened and changed.
/// </summary>
public sealed class TaxAgenciesJourneyTests
{
    private readonly SiteFixture _site;

    public TaxAgenciesJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_ChangesTheLimitsAndDueDatesOfAnAgency_AndTheRestStays(string viewportName)
    {
        // Arrange: a site of its own, so no other journey sees the change.
        await using var page = await OpenAsync(viewportName);
        var list = new AdminListPage(page);

        // Act and assert
        await page.GotoAsync("Admin/payroll/tax-agencies");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(57);
        await list.SearchAsync("new york state");
        await list.CheckAsync("tax-agencies");

        await list.SearchAsync("internal revenue");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(4);
        await list.VisibleRows.Filter(new() { HasNotText = "Unemployment" }).Filter(new() { HasNotText = "Farm workers" }).Filter(new() { HasNotText = "Contractors" })
            .GetByRole(AriaRole.Link, new() { Name = "Internal Revenue Service" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Paid with the return below")).ToHaveValueAsync("2500");
        await Assertions.Expect(page.Page.Locator("[data-agency-band]")).ToHaveCountAsync(3);
        await Assertions.Expect(page.Page.Locator("[data-agency-schedule]")).ToHaveCountAsync(2);
        await page.ScreenshotAsync("tax-agency-edit");

        // A due date needs its number.
        var schedule = page.Page.Locator("[data-agency-schedule]").Last;

        await page.Page.GetByLabel("Paid with the return below").FillAsync("3000.50");
        await schedule.GetByLabel("Schedule", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "Monthly" });
        await schedule.GetByLabel("Is due on").SelectOptionAsync(new SelectOptionValue { Label = "Day of the month" });
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Enter the number of each due date.")).ToBeVisibleAsync();

        await page.Page.Locator("[data-agency-schedule]").Filter(new() { HasText = "Schedule 2" }).GetByLabel("Number").First.FillAsync("15");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The tax agency has been updated.")).ToBeVisibleAsync();

        await list.SearchAsync("internal revenue");
        await list.VisibleRows.Filter(new() { HasNotText = "Unemployment" }).Filter(new() { HasNotText = "Farm workers" }).Filter(new() { HasNotText = "Contractors" })
            .GetByRole(AriaRole.Link, new() { Name = "Internal Revenue Service" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Paid with the return below")).ToHaveValueAsync("3000.50");
        await Assertions.Expect(page.Page.GetByLabel("Due the next working day from")).ToHaveValueAsync("100000");
        await Assertions.Expect(page.Page.Locator("[data-agency-schedule]")).ToHaveCountAsync(3);
        await Assertions.Expect(page.Page.Locator("[data-agency-band]")).ToHaveCountAsync(3);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_EndsATaxHoliday(string viewportName)
    {
        // Arrange
        await using var page = await OpenAsync(viewportName);
        var list = new AdminListPage(page);

        // Act and assert
        await page.GotoAsync("Admin/payroll/tax-holidays");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(13);
        await list.CheckAsync("tax-holidays");
        await list.SearchAsync("memorial");
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("Last Monday of May");
        await list.VisibleRows.First.GetByRole(AriaRole.Link, new() { Name = "Memorial Day" }).ClickAsync();
        await page.ScreenshotAsync("tax-holiday-edit");

        await page.Page.GetByLabel("Day of the month").FillAsync("30");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("not both").First).ToBeVisibleAsync();

        await page.Page.GetByLabel("Day of the month").FillAsync(string.Empty);
        await page.Page.GetByLabel("Last year").FillAsync("2030");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The tax holiday has been updated.")).ToBeVisibleAsync();
        await list.SearchAsync("memorial");
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("To 2030");
        Assert.Empty(page.Problems);
    }

    private async Task<SitePage> OpenAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.Payroll);
        var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }
}
