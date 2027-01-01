using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Overtime paid before its federal part was recorded: the W-2 filing works it out and asks to check it, a person types
/// the right amount, and the profile says when the federal rule leaves someone out.
/// </summary>
public sealed class W2OvertimeJourneyTests
{
    private readonly SiteFixture _site;

    public W2OvertimeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task OvertimeThatWasntRecorded_IsAskedAbout_AndTheTypedAmountSettlesIt(string viewportName)
    {
        // Arrange: a site of its own with the federal income tax rule of 2026, which has the hours and the premium of
        // qualified overtime, so no other journey gets the rule.
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", PayrollConstants.Features.UnitedStates);

        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "IncomeTaxUnitedStatesFederal2026"));

        // 80 hours at 20.00 and 10 at 1.5 in two weeks, with nothing recorded on the overtime line.
        var ids = await PayrollJourney.SeedAsync(_site, "w2overtime-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 11, 20),
                PayrollJourney.Earn(codes["REG"], 1600, 80, 20),
                PayrollJourney.Earn(codes["OT"], 300, 10, 30),
                PayrollJourney.Tax(UnitedStatesTaxCodes.IncomeTax, "US", 1900, 150)),
        ], tenant: tenant.Name);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.FormW2, 2026, 0, tenant.Name);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "w2-overtime-to-check");
        await Assertions.Expect(page.Page.GetByText("12TT: 100.00")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Check 12TT")).ToBeVisibleAsync();

        // Act
        await page.Page.Locator("#typedBox").SelectOptionAsync("person:12TT");
        await page.Page.Locator("#typedPerson").SelectOptionAsync(new SelectOptionValue { Label = ids.PersonName });
        await page.Page.Locator("#typedAmount").FillAsync("80");
        await page.Page.Locator("#typedReason").FillAsync("Two of the hours were in a week of 40");
        await page.SubmitAsync("Save amount");

        // Assert
        await Assertions.Expect(page.Page.GetByText("12TT: 80.00").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Check 12TT")).ToHaveCountAsync(0);

        // Taken back, the form's own figure returns.
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("12TT: 100.00")).ToBeVisibleAsync();

        // The federal rule doesn't cover the person: nothing is qualified and nothing is asked.
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{ids.ProfileId}");
        await page.Page.GetByLabel("Not covered by the federal overtime rule").CheckAsync();
        await page.SubmitAsync("Save");
        await page.GotoPrivateAsync($"Admin/payroll/filings/{filingId}");
        await page.SubmitAsync("Prepare again");
        await Assertions.Expect(page.Page.GetByText("Check 12TT")).ToHaveCountAsync(0);
        await PayrollJourney.CheckAsync(page, "w2-overtime-filing");
    }
}
