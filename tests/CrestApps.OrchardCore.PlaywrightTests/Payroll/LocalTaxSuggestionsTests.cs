using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// The local tax codes of someone who lives in Columbus Grove and works in Columbus are looked up from the two
/// addresses, and go on their Ohio tax election once a person marks them.
/// </summary>
public sealed class LocalTaxSuggestionsTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public LocalTaxSuggestionsTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheCodesOfTheAddresses_AreSuggested_AndUsedOnceConfirmed(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.InTenantAsync(async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();

            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id == "CrestApps.OrchardCore.Payroll.LocalTaxes"), force: true);
        });
        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesOhio2027");
        await _payroll.ChangeCompanyAsync(employer => employer.Address = new Address { AddressLine1 = "65 E State St", City = "Columbus", Region = "OH", PostalCode = "43215", Country = "US" });

        var person = await _payroll.AddPaidPersonAsync("Ana Reyes " + viewportName, "OH", "Columbus Grove", "45830", 2000m);

        await _payroll.InTenantAsync(async services =>
        {
            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.FindByIdAsync(person.ItemId);

            profile.Elections.Add(new TaxElection { Jurisdiction = "US-OH", EffectiveFrom = new DateOnly(2026, 1, 1), Values = new() { ["Allowances"] = "2" } });
            await profiles.UpdateAsync(profile);
        });

        // Act: nothing is looked up until the button is pressed.
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{person.ItemId}");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Suggest local tax codes" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("201 S Main St").Or(page.Page.GetByText("Columbus Grove"))).ToBeVisibleAsync();
        await page.Page.GetByLabel("Codes start on").FillAsync("2027-03-01");
        await page.CheckAsync("payroll-local-taxes");
        await page.SubmitAsync("Look up the addresses");

        var codes = page.Page.Locator("[data-local-tax-codes]");

        await Assertions.Expect(codes.GetByLabel("US-OH, by the work: use 18000")).Not.ToBeCheckedAsync();
        await page.CheckAsync("payroll-local-taxes-found");

        // Nothing marked changes nothing.
        await page.SubmitAsync("Use the marked codes");
        await Assertions.Expect(page.Page.GetByText("Mark the codes to use.").First).ToBeVisibleAsync();
        await page.CheckAsync("payroll-local-taxes-unmarked");

        await codes.GetByLabel("US-OH, by the home: use 6901").CheckAsync();
        await codes.GetByLabel("US-OH, by the work: use 18000").CheckAsync();
        await page.SubmitAsync("Use the marked codes");

        // Assert: the new election has the codes and what the certificate already said.
        var election = page.Page.Locator("tr", new() { HasText = "18000" }).First;

        await Assertions.Expect(election).ToContainTextAsync("6901");
        await Assertions.Expect(election).ToContainTextAsync("2");
    }
}
