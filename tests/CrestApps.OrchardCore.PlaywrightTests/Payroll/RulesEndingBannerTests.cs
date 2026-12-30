using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Pay runs and Income tax rules say when the rules a company needs run out, and link to Payroll tax
/// updates when the site ships the next ones.
/// </summary>
public sealed class RulesEndingBannerTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public RulesEndingBannerTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ARuleThatEnds_IsOnBothPages_UntilThereIsALaterOne(string viewportName)
    {
        // Arrange: Medicare ended with 2026, and its 2027 rule is in a recipe of this site; a levy ends within a month.
        await using var page = await _payroll.OpenAsync(viewportName);
        var levy = "US-LEVY-" + viewportName.ToUpperInvariant();
        var ends = _payroll.Today.AddDays(30);

        await AddRuleAsync("US-MED-EE", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await AddRuleAsync(levy, new DateOnly(2026, 1, 1), ends);

        // Act
        await page.GotoPrivateAsync("Admin/payroll/pay-runs");

        var banner = page.Page.Locator("[data-tax-rules-ending]");

        // Assert
        await Assertions.Expect(banner).ToContainTextAsync("Income tax rules are running out");
        await Assertions.Expect(banner).ToContainTextAsync(levy);
        await Assertions.Expect(banner.GetByRole(AriaRole.Link, new() { Name = "United States Income Tax: federal rules for 2027" })).ToHaveAttributeAsync("href", new System.Text.RegularExpressions.Regex("/Admin/taxation/payroll-tax-updates$"));
        await CheckAsync(page, "payroll-rules-ending-pay-runs");

        await banner.GetByRole(AriaRole.Link, new() { Name = "Income tax rules" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-tax-rules-ending]")).ToContainTextAsync(levy);
        await CheckAsync(page, "payroll-rules-ending-rules");

        await page.Page.Locator("[data-tax-rules-ending]").GetByRole(AriaRole.Link, new() { Name = "United States Income Tax: federal rules for 2027" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("nav[aria-label='Breadcrumb']").GetByText("Payroll tax updates")).ToBeVisibleAsync();

        // The next version is added: the levy is no longer named.
        await AddRuleAsync(levy, ends.AddDays(1), null);
        await page.GotoPrivateAsync("Admin/payroll/pay-runs");
        await Assertions.Expect(page.Page.Locator("[data-tax-rules-ending]")).Not.ToContainTextAsync(levy);
    }

    private Task AddRuleAsync(string code, DateOnly from, DateOnly? to)
        => _payroll.InTenantAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();

            if ((await rules.ListAsync()).Any(existing => existing.TaxCode == code && existing.EffectiveFrom == from))
            {
                return;
            }

            var rule = await rules.NewAsync();

            rule.Name = code;
            rule.TaxCode = code;
            rule.Jurisdiction = "US";
            rule.Category = IncomeTaxCategories.SocialInsurance;
            rule.Rate = 1m;
            rule.EffectiveFrom = from;
            rule.EffectiveTo = to;
            await rules.CreateAsync(rule);
        });

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
