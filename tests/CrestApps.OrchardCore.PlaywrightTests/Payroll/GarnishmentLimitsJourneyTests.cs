using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Payroll › Management › Garnishment limits: the records the recipe adds when Garnishments is turned on, and a limit that
/// changes on a day.
/// </summary>
public sealed class GarnishmentLimitsJourneyTests
{
    private readonly SiteFixture _site;

    public GarnishmentLimitsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_EndsALimit_AndAddsTheOneThatFollows(string viewportName)
    {
        // Arrange: a site of its own, so no other journey sees the change.
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.Garnishments);
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        var list = new AdminListPage(page);

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert
        await page.GotoAsync("Admin/payroll/garnishment-limits");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(7);
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("50% to 65%");
        await list.CheckAsync("garnishment-limits");

        // The new minimum wage can't start while the old limit has no last day.
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add garnishment limit" }).ClickAsync();
        await FillAsync(page.Page);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Another limit of this kind").First).ToBeVisibleAsync();

        await page.GotoAsync("Admin/payroll/garnishment-limits");
        await list.SearchAsync("creditor");
        await list.VisibleRows.First.GetByRole(AriaRole.Link, new() { Name = "Creditor" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Pay left each week")).ToHaveValueAsync("217.5");
        await page.ScreenshotAsync("garnishment-limit-edit");
        await page.Page.GetByLabel("Last day").FillAsync("2027-06-30");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The garnishment limit has been updated.")).ToBeVisibleAsync();

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add garnishment limit" }).ClickAsync();
        await FillAsync(page.Page);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The garnishment limit has been added.")).ToBeVisibleAsync();
        await list.SearchAsync("creditor");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(2);
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("Leaves 300.00 a week");
        Assert.Empty(page.Problems);
    }

    private static async Task FillAsync(IPage page)
    {
        await page.GetByLabel("Kind").SelectOptionAsync("Creditor");
        await page.GetByLabel("First day").FillAsync("2027-07-01");
        await page.GetByLabel("Limit (% of disposable earnings)").FillAsync("25");
        await page.GetByLabel("Pay left each week").FillAsync("300");
        await page.GetByLabel("Order of withholding").FillAsync("60");
    }
}
