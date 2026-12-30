using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A person was paid before the year's tax rules were on the site. Once they are, "Missing taxes" lists the pay with what
/// each tax comes to, and the choice becomes the inputs of a pay run.
/// </summary>
public sealed class FindMissingTaxesTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public FindMissingTaxesTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task PayWithoutTaxes_IsListed_AndTheChoiceBecomesInputsOfARun(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);
        var name = "Lee Park " + viewportName;
        var profile = await _payroll.AddPersonAsync(name);

        await _payroll.AddStatementAsync(profile, name, _payroll.Today, 2000);

        // The rules of the year come after the pay, which opens the check with the reason.
        await _payroll.InTenantAsync(services => OrchardTestHost.RunHarvestedRecipeAsync(services, $"IncomeTaxUnitedStatesFederal{_payroll.Today.Year}"));

        // Act: Liabilities says that pay needs a look, and links to it.
        await page.GotoAsync("Admin/payroll/liabilities");
        await page.Page.Locator("[data-open-pay-tax-reviews]").GetByRole(AriaRole.Link, new() { Name = "Missing taxes" }).ClickAsync();

        await Assertions.Expect(page.Page.Locator("[data-pay-tax-review]").First).ToContainTextAsync("Social Security");

        var row = page.Page.Locator("[data-list-management] .item").Filter(new() { HasText = name });

        await Assertions.Expect(row).ToContainTextAsync("Decide");
        await CheckAsync(page, "payroll-missing-taxes");

        await row.GetByRole(AriaRole.Link, new() { Name = "Open", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-SS-EE" })).ToContainTextAsync("124.00");
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-MED-ER" })).ToContainTextAsync("29.00");
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-FUTA" })).ToContainTextAsync("12.00");
        await CheckAsync(page, "payroll-missing-taxes-pay");

        // Leaving the pay as it is asks why; a correction run doesn't.
        await page.Page.GetByLabel("Record it in a correction run of its own, and the employer pays the employee's share").CheckAsync();
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save the decision" }).ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync(new Regex("/payroll/pay-runs/"));
        await Assertions.Expect(page.Page.GetByText("The taxes were added to the inputs of the pay run")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("#inputs tbody tr")).ToHaveCountAsync(6);
        await CheckAsync(page, "payroll-missing-taxes-run");

        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Calculate" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Submit for approval" })).ToBeEnabledAsync();

        await page.GotoAsync("Admin/payroll/missing-taxes");
        await Assertions.Expect(page.Page.Locator("[data-list-management] .item").Filter(new() { HasText = name })).ToContainTextAsync("In an open pay run");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
