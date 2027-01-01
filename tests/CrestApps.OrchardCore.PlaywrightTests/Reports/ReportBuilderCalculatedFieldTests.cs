using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Reports;

/// <summary>
/// A calculated field that reads a removed data set stays in the design so its formula isn't lost, so the builder has to
/// list it: before, nothing on the page could correct or delete it, and the report could not be published.
/// </summary>
public sealed class ReportBuilderCalculatedFieldTests
{
    private readonly SiteFixture _site;

    public ReportBuilderCalculatedFieldTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task RemovingADataSet_LeavesItsCalculatedFieldsToCorrectOrDelete(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The test turns the report builder on for the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, ReportsConstants.BuilderFeature);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await page.GotoAsync("Admin/reports/builder/create");
        await page.Page.GetByRole(AriaRole.Tab, new() { Name = "Design", Exact = true }).ClickAsync();
        await AddDataSetAsync(page, "Users");
        await AddDataSetAsync(page, "User roles");

        // The report is complete, so the calculated field is its only problem.
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add to columns: User name", Exact = true }).First.ClickAsync();

        // Act: a calculated field reads the second data set, which is then removed.
        var field = await page.Page.Locator("[data-field-key$='.RoleName']").First.GetAttributeAsync("data-field-key");

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "New", Exact = true }).ClickAsync();
        await page.Page.Locator(".modal.show input[aria-label='Label']").FillAsync("Role in capitals");
        await page.Page.Locator(".modal.show textarea").FillAsync($"UPPER([{field}])");
        await page.ScreenshotAsync("report-builder-formula");
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync(new() { Timeout = 8000 });
        await page.Page.Locator(".modal.show").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Page.Locator("button[aria-label^='Remove data set: User roles']").ClickAsync();

        // Assert: the field is listed as broken, and deleting it clears the problem.
        var delete = page.Page.GetByRole(AriaRole.Button, new() { Name = "Delete calculated field: Role in capitals" });

        await Assertions.Expect(delete).ToBeVisibleAsync();
        await delete.ScrollIntoViewIfNeededAsync();
        await page.ScreenshotAsync("report-builder-broken-field");
        PageAssert.NoFindings("report-builder-broken-field", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

        await delete.ClickAsync();
        await Assertions.Expect(page.Page.GetByText("This design has problems:")).ToBeHiddenAsync();
        await Assertions.Expect(page.Page.GetByText("Role in capitals")).ToHaveCountAsync(0);
    }

    private static async Task AddDataSetAsync(SitePage page, string name)
    {
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add data set" }).First.ClickAsync();
        await page.Page.Locator(".modal.show input[type='search']").FillAsync(name);
        await page.Page.Locator(".modal.show .card, .modal.show .col").Filter(new() { Has = page.Page.GetByText(name, new() { Exact = true }) })
            .GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).First.ClickAsync();
        await page.Page.Locator(".modal.show").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Page.Locator($"button[aria-label='Remove data set: {name}']").WaitForAsync();
    }
}
