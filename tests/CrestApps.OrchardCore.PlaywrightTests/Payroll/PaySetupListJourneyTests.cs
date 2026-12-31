using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// The lists of Pay Setup on a site where no other feature is turned on: an administrator searches the pay codes, adds a
/// pay schedule and deletes it. The site is a tenant of its own, because the features of the shared site turn on CrestApps
/// Resources, which defines the script the lists need.
/// </summary>
public sealed class PaySetupListJourneyTests
{
    private const string ScheduleName = "Every two weeks";

    private readonly SiteFixture _site;

    public PaySetupListJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesPayCodes_AndAddsAndDeletesAPaySchedule_WhenNoOtherFeatureIsOn(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.PaySetup);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        var list = new AdminListPage(page);

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert: the usual pay codes are listed, and the search box filters them.
        await page.GotoAsync("Admin/payroll/setup/pay-codes");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(8);
        await list.CheckAsync("pay-codes");

        await list.SearchAsync("overtime");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await Assertions.Expect(list.Row("Overtime")).ToBeVisibleAsync();

        await list.SearchAsync("no such code");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(0);
        await Assertions.Expect(list.NoResults).ToBeVisibleAsync();
        await list.CheckAsync("pay-codes-no-results");

        // A pay schedule is added, and shown.
        await page.GotoAsync("Admin/payroll/setup/pay-schedules");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(page.Page.GetByText("No pay schedule has been added yet.")).ToBeVisibleAsync();
        await list.CheckAsync("pay-schedules-empty");

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add pay schedule" }).ClickAsync();
        await page.Page.Locator("input[name='PaySchedule.Name']").FillAsync(ScheduleName);
        await page.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await Assertions.Expect(list.Row(ScheduleName)).ToBeVisibleAsync();
        await list.CheckAsync("pay-schedules");

        // Deleting it asks first, and keeps it when the answer is no.
        await list.AskAsync(list.Row(ScheduleName));
        await Assertions.Expect(list.Question).ToContainTextAsync("Delete it?");
        await page.ScreenshotAsync("pay-schedules-delete");
        await list.AnswerAsync(confirm: false);
        await Assertions.Expect(list.Row(ScheduleName)).ToBeVisibleAsync();

        await list.AskAsync(list.Row(ScheduleName));
        await list.AnswerAsync(confirm: true);
        await Assertions.Expect(page.Page.GetByText("The pay schedule has been removed.")).ToBeVisibleAsync();
        await Assertions.Expect(list.Row(ScheduleName)).ToHaveCountAsync(0);
        Assert.Empty(page.Problems);
    }
}
