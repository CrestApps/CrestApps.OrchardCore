using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A person who lives in New Jersey and works in New York: the state of work withholds, the home state's tax is what the
/// other one's leaves, and unemployment insurance goes to one state only.
/// </summary>
public sealed class TwoStatesTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public TwoStatesTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task LivingInOneStateAndWorkingInAnother_IsTaxedByTheStateOfWork_AndInsuredThere(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesNewYork2027", "IncomeTaxUnitedStatesNewJersey2027");
        await _payroll.ChangeCompanyAsync(employer =>
        {
            employer.WorkJurisdictions = ["US", "US-NY"];
            employer.Registrations =
            [
                new() { Jurisdiction = "US", AccountId = "12-3456789" },
                new() { Jurisdiction = "US-NY", AccountId = "NY1" },
                new() { Jurisdiction = "US-NJ", AccountId = "NJ1" },
            ];
            employer.TaxValues = [PayrollTaxPages.Rate("US-NY-SUI", 4.1m)];
        });

        var person = await _payroll.AddPaidPersonAsync("Sam Okoro " + viewportName, "NJ", "Hoboken", "07030", 3000m);

        // Act
        await page.PreviewAsync(person);

        // Assert
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-NY-SIT" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-NY-SUI" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-NJ-SUI" })).ToHaveCountAsync(0);
        await page.CheckAsync("payroll-two-states-preview");

        // The person's unemployment insurance is moved to the state they live in.
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{person.ItemId}");
        await page.Page.Locator("select[name$='UnemploymentJurisdiction']").SelectOptionAsync("US-NJ");
        await page.CheckAsync("payroll-two-states-profile");
        await page.SubmitAsync("Save");
        await page.PreviewAsync(person);
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-NJ-SUI" }).First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "US-NY-SUI" })).ToHaveCountAsync(0);
    }
}
