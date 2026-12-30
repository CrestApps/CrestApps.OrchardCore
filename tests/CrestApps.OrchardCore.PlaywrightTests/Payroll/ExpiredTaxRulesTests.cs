using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A pay with a tax whose rule ended is stopped, and goes on with a warning once the company records who calculates the
/// tax and until when.
/// </summary>
public sealed class ExpiredTaxRulesTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public ExpiredTaxRulesTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ARuleThatEnded_StopsThePay_UntilAnExceptionSaysWhoCalculatesTheTax(string viewportName)
    {
        // Arrange: Social Security's rule of 2027 ended in January.
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027");
        await _payroll.InTenantAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();

            foreach (var rule in (await rules.ListAsync()).Where(rule => rule.TaxCode == "US-SS-EE").ToList())
            {
                rule.EffectiveTo = new DateOnly(2027, 1, 31);
                await rules.UpdateAsync(rule);
            }
        });
        await _payroll.ChangeCompanyAsync(employer => employer.TaxExceptions = []);

        var person = await _payroll.AddPaidPersonAsync("Kim Lund " + viewportName, "TX", "Austin", 1000m);

        // Act
        await page.PreviewAsync(person);

        // Assert
        await Assertions.Expect(page.Page.Locator(".alert-danger")).ToContainTextAsync("US-SS-EE");
        await Assertions.Expect(page.Page.Locator(".alert-danger").GetByRole(AriaRole.Link, new() { Name = "Income tax rules" }).First).ToBeVisibleAsync();
        await page.CheckAsync("payroll-expired-rules-preview");

        // The company records an outside provider, with a last day.
        await page.GotoAsync("Admin/payroll/company");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add exception" }).ClickAsync();
        await page.Page.Locator("select[name*='TaxExceptions['][name$='Jurisdiction']").Last.SelectOptionAsync("US");
        await page.Page.Locator("input[name*='TaxExceptions['][name$='TaxCode']").Last.FillAsync("US-SS-EE");
        await page.Page.Locator("input[name*='TaxExceptions['][name$='Reason']").Last.FillAsync("Our payroll provider pays it");
        await page.Page.Locator("input[name*='TaxExceptions['][name$='LastDay']").Last.FillAsync("2027-06-30");
        await page.CheckAsync("payroll-tax-exception-company");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Your company's payroll details have been saved.")).ToBeVisibleAsync();

        await page.PreviewAsync(person);
        await Assertions.Expect(page.Page.Locator(".alert-danger")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator(".alert-warning", new() { HasText = "recorded as calculated elsewhere" })).ToContainTextAsync("Our payroll provider pays it");
        await page.CheckAsync("payroll-tax-exception-preview");
    }
}
