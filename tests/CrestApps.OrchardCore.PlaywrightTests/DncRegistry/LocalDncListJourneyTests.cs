using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.DncRegistry;

/// <summary>
/// The Local DNC registry page on a site where nothing but the Local Do Not Call Registry is turned on: an administrator
/// uploads a list, finds it on a page that works, and deletes it once the question that names it is answered. The site is
/// a tenant of its own, because the features of the shared site turn on CrestApps Resources, which defines the script the
/// rows of the page need.
/// </summary>
public sealed class LocalDncListJourneyTests
{
    private const string ListPath = "Admin/dnc-registry/local/Index";
    private const string ListName = "June 2026 DNC update";

    private readonly SiteFixture _site;

    public LocalDncListJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Administrator_UploadsAList_AndDeletesIt_WhenNoOtherFeatureIsOn(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, DncRegistryConstants.Features.Local);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync(ListPath);
        await Assertions.Expect(page.Page.GetByText("No local DNC lists have been uploaded yet.")).ToBeVisibleAsync();
        await CheckAsync(page, "local-dnc-empty");

        // Act: upload a list.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Upload new list" }).ClickAsync();
        await page.Page.Locator("input[name$='.Name']").FillAsync(ListName);
        await page.Page.Locator("select[name$='.CountryCode']").SelectOptionAsync("US");
        await page.Page.Locator("input[type='file']").SetInputFilesAsync(new FilePayload
        {
            Name = "june-2026.csv",
            MimeType = "text/csv",
            Buffer = "+12025550101\n+12025550102\n"u8.ToArray(),
        });
        await CheckAsync(page, "local-dnc-upload");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Upload", Exact = true }).ClickAsync();

        // Assert: the page that shows the list has its scripts, the shared browser helpers among them, and its styles.
        await Assertions.Expect(Row(page)).ToBeVisibleAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.Locator("script[src*='/crestapps-browser.']")).ToHaveCountAsync(1);
        Assert.True(await page.Page.EvaluateAsync<bool>("() => typeof window.crestapps?.confirm === 'function' && typeof window.bootstrap === 'object'"));
        Assert.NotEmpty(await page.Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--bs-body-color')"));
        await CheckAsync(page, "local-dnc-list");

        // Act and assert: deleting asks a question that names the list, and keeps the list when it is not answered.
        await AskToDeleteAsync(page);
        await Assertions.Expect(page.Page.Locator(".modal.show .modal-body")).ToContainTextAsync($"Are you sure you want to delete the list '{ListName}'?");
        await page.ScreenshotAsync("local-dnc-delete");
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show")).ToHaveCountAsync(0);
        await Assertions.Expect(Row(page)).ToBeVisibleAsync();

        // Act: answer the question.
        await AskToDeleteAsync(page);
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText($"Your request to delete the list '{ListName}' has been received.")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    private static ILocator Row(SitePage page)
        => page.Page.Locator(".item").Filter(new() { HasText = ListName });

    private static async Task AskToDeleteAsync(SitePage page)
    {
        var delete = Row(page).Locator("a[href*='/dnc-registry/local/Delete/']");

        // The site's admin settings decide whether the row shows its actions as buttons or in a menu.
        if (!await delete.IsVisibleAsync())
        {
            await Row(page).Locator("[data-bs-toggle='dropdown']").ClickAsync();
        }

        await delete.ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show")).ToBeVisibleAsync();
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
