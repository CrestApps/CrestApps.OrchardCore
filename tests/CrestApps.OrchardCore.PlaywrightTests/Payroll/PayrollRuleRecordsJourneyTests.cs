using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Payroll › Management › State pay rules, New hire rules and Tipped occupations: the records the recipes add, and a
/// change to each list.
/// </summary>
public sealed class PayrollRuleRecordsJourneyTests
{
    private readonly SiteFixture _site;

    public PayrollRuleRecordsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_ChangesTheRecordsTheRecipesAdded(string viewportName)
    {
        // Arrange: a site of its own, so no other journey sees the change.
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.UnitedStates);
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        var list = new AdminListPage(page);

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert: a state that taxes a deferral the others don't.
        await page.GotoAsync("Admin/payroll/state-pay-rules");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(7);
        await list.CheckAsync("state-pay-rules");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add state pay rule" }).ClickAsync();
        await page.Page.GetByLabel("State", new() { Exact = true }).FillAsync("us-pa");
        await page.Page.GetByLabel("Tax", new() { Exact = true }).SelectOptionAsync("IncomeTax");
        await page.Page.GetByLabel("Form boxes").FillAsync("W2:12D, W2:12AA");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Another rule of this state").First).ToBeVisibleAsync();
        await page.ScreenshotAsync("state-pay-rule-edit");
        await page.Page.GetByLabel("Form boxes").FillAsync("W2:12AA");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.GetByText("The state pay rule has been added.")).ToBeVisibleAsync();
        await list.SearchAsync("w2:12aa");
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("US-PA");

        // The days of a state that had none.
        await page.GotoAsync("Admin/payroll/new-hire-rules");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(13);
        await list.CheckAsync("new-hire-rules");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add new hire rule" }).ClickAsync();
        await page.Page.GetByLabel("Country or state").FillAsync("US-TX");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Enter the days to report a hire").First).ToBeVisibleAsync();
        await page.Page.GetByLabel("Days to report a hire").FillAsync("20");
        await page.ScreenshotAsync("new-hire-rule-edit");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.GetByText("The new hire rule has been added.")).ToBeVisibleAsync();
        await list.SearchAsync("us-tx");
        await Assertions.Expect(list.VisibleRows.First).ToContainTextAsync("20 days to report a hire");

        // An occupation the list gains is offered on a pay profile.
        await page.GotoAsync("Admin/payroll/tipped-occupations");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(72);
        await list.CheckAsync("tipped-occupations");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add tipped occupation" }).ClickAsync();
        await page.Page.GetByLabel("Code", new() { Exact = true }).FillAsync("102");
        await page.Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Drone pilots");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Another occupation has this code").First).ToBeVisibleAsync();
        await page.Page.GetByLabel("Code", new() { Exact = true }).FillAsync("811");
        await page.ScreenshotAsync("tipped-occupation-edit");
        await SaveAsync(page.Page);
        await Assertions.Expect(page.Page.GetByText("The tipped occupation has been added.")).ToBeVisibleAsync();
        await list.SearchAsync("drone");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        Assert.Empty(page.Problems);
    }

    private static Task SaveAsync(IPage page)
        => page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
}
