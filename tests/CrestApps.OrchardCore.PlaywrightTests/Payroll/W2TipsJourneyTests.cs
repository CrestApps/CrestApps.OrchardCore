using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A person paid tips in 2026: the W-2 filing notes that their occupation is missing, the pay profile gets it, and the
/// filing prepared again has the tips as code TP and the occupation in box 14b.
/// </summary>
public sealed class W2TipsJourneyTests
{
    private readonly SiteFixture _site;

    public W2TipsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheOccupationOfAPersonWithTips_IsAskedFor_SetOnTheProfile_AndReportedInBox14b(string viewportName)
    {
        // Arrange: 1,000.00 of wages with 340.00 of charged and 60.00 of cash tips.
        var ids = await PayrollJourney.SeedAsync(_site, "w2tips-" + viewportName, codes =>
        {
            return
            [
                PayrollJourney.Statement(new DateOnly(2026, 11, 20), PayrollJourney.Earn(codes["REG"], 1000), PayrollJourney.Earn(codes["TIPS"], 340), PayrollJourney.Earn(codes["TIPS"], 60),
                    PayrollJourney.Tax(UnitedStatesTaxCodes.IncomeTax, "US", 1400, 100), PayrollJourney.Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 1400, 86.80m), PayrollJourney.Tax(UnitedStatesTaxCodes.Medicare, "US", 1400, 20.30m)),
            ];
        });
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.FormW2, 2026, 0);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act: the filing asks for the occupation.
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "w2-tips-missing-occupation");
        await Assertions.Expect(page.Page.GetByText("tipped occupation", new() { Exact = false }).First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Check 14b")).ToBeVisibleAsync();

        // The profile gets it.
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employees/edit/{ids.ProfileId}", "w2-tips-pay-profile");
        await page.Page.Locator("select[id$=_TippedOccupation], select#TippedOccupation").SelectOptionAsync("102");
        await page.Page.Locator(".action-bar-bottom button[type=submit]").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // The filing is prepared again.
        await page.GotoAsync($"Admin/payroll/filings/{filingId}");
        await page.Page.GetByText("Prepare again", new() { Exact = true }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        await Assertions.Expect(page.Page.GetByText("14b: 102")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("12TP: 400.00")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Check 14b")).ToHaveCountAsync(0);

        // An amount the statements can't tell is typed on the draft, and shows with its reason.
        await page.Page.Locator("#typedBox").SelectOptionAsync("person:12TT");
        await page.Page.Locator("#typedPerson").SelectOptionAsync(new SelectOptionValue { Label = ids.PersonName });
        await page.Page.Locator("#typedAmount").FillAsync("125.50");
        await page.Page.Locator("#typedReason").FillAsync("From the time cards");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save amount" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("12TT: 125.50").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("From the time cards")).ToBeVisibleAsync();
        await PayrollJourney.CheckAsync(page, "w2-tips-filing");
    }
}
