using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// City taxes: a service fee for each week is kept on its rule, and an Ohio municipality's tax follows the code on the
/// person's certificate.
/// </summary>
public sealed class CityTaxesTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public CityTaxesTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACitysWeeklyFee_IsShownOnItsRule(string viewportName)
    {
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesWestVirginia2027");

        var id = await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync()).First(rule => rule.Jurisdiction == "US-WV-HUNTINGTON").ItemId);

        await page.GotoPrivateAsync("Admin/taxation/income-tax-rules/edit/" + id);
        await Assertions.Expect(page.Page.GetByLabel("Each week", new() { Exact = true })).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("^[1-9]"));
        await page.CheckAsync("income-tax-rule-weekly-amount");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOhioMunicipalitysTax_FollowsTheCodeOnTheCertificate(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesOhio2027");
        await _payroll.ChangeCompanyAsync(employer =>
        {
            employer.WorkJurisdictions = ["US", "US-OH"];
            employer.Registrations = [new() { Jurisdiction = "US", AccountId = "12-3456789" }, new() { Jurisdiction = "US-OH", AccountId = "OH1" }];
            employer.TaxValues = [PayrollTaxPages.Rate("US-OH-SUI", 2.7m)];
        });

        var person = await _payroll.AddPaidPersonAsync("Omar Diaz " + viewportName, "OH", "Columbus", "43215", 2000m);

        // Act
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{person.ItemId}");
        await page.Page.Locator("[data-election-jurisdiction]").FillAsync("US-OH");
        await page.Page.Locator("#election-WorkLocalCode").FillAsync("18000");
        await page.Page.Locator("input[type=date][name$='NewEffectiveFrom']").FillAsync("2027-01-01");
        await page.CheckAsync("payroll-ohio-certificate");
        await page.SubmitAsync("Save");

        // Assert: Columbus takes 2.5% of 2,000.
        await page.PreviewAsync(person);
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-OH-MUNI" }).First).ToContainTextAsync("50.00");
        await page.CheckAsync("payroll-ohio-municipal-preview");
    }
}
