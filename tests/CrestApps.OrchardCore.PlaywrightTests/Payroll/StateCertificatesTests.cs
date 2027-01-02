using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A state's withholding certificate is entered on a pay profile with the state's own questions, and the next pay follows
/// it; a person who lives in one state and works in another has both states' taxes.
/// </summary>
public sealed class StateCertificatesTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public StateCertificatesTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AStatesCertificate_HasItsOwnQuestions_AndTheNextPayFollowsIt(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesGeorgia2027");
        await _payroll.ChangeCompanyAsync(employer =>
        {
            employer.WorkJurisdictions = ["US", "US-GA"];
            employer.Registrations = [new() { Jurisdiction = "US", AccountId = "12-3456789" }, new() { Jurisdiction = "US-GA", AccountId = "GA1" }];
            employer.TaxValues = [PayrollTaxPages.Rate("US-GA-SUI", 2.7m)];
        });

        var person = await _payroll.AddPaidPersonAsync("Ana Reyes " + viewportName, "GA", "Savannah", "31401", 2000m);

        // Act: the state's form replaces the fields as its code is typed.
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{person.ItemId}");
        await page.Page.Locator("[data-election-jurisdiction]").FillAsync("US-GA");
        await page.Page.Locator("#election-FilingStatus").SelectOptionAsync("C");
        await page.Page.Locator("#election-Allowances").FillAsync("2");
        await page.Page.Locator("input[type=date][name$='NewEffectiveFrom']").FillAsync("2027-01-01");
        await page.CheckAsync("payroll-state-certificate-edit");
        await page.SubmitAsync("Save");

        // Assert
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{person.ItemId}");
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-GA" }).First).ToContainTextAsync("Total allowances (line 7): 2");

        await page.PreviewAsync(person);
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-GA-SIT" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-GA-SUI" })).ToBeVisibleAsync();
        await page.CheckAsync("payroll-state-certificate-preview");
    }
}
