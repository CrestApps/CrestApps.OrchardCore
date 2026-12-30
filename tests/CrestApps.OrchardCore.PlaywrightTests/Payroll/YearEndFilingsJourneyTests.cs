using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// The year-end filings beside the W-2: a contractor's tips on Form 1099-NEC with where to file it, the credit reduction
/// of Form 940 with its Schedule A, and a yearly figure that has to be confirmed before a form is marked as filed.
/// </summary>
public sealed class YearEndFilingsJourneyTests
{
    private readonly SiteFixture _site;

    public YearEndFilingsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AContractorsTips_AreInBox1b_AndThePageLinksToIris(string viewportName)
    {
        // Arrange: 3,000.00 paid, 500.00 of it tips, with no occupation on the profile.
        var ids = await PayrollJourney.SeedAsync(_site, "nec-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 11, 20), PayrollJourney.Earn(codes["REG"], 2500), PayrollJourney.Earn(codes["TIPS"], 500)),
        ], profile => profile.WorkerType = PayWorkerType.Contractor);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form1099Nec, 2026, 0);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "nec-filing");

        // Assert
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "Lee Park" }).GetByRole(AriaRole.Cell, new() { Name = "500.00", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Check 1c")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Link, new() { Name = "Open the agency's page" })).ToHaveAttributeAsync("href", "https://www.irs.gov/filing/e-file-information-returns-with-iris");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task WorkInTwoStates_ShowsScheduleA_WithTheReductionOfOne(string viewportName)
    {
        // Arrange: 5,000 in Texas then 6,000 in California: 2,000 of them are under the wage base.
        var ids = await PayrollJourney.SeedAsync(_site, "futa-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 2, 20), PayrollJourney.Earn(codes["REG"], 5000), StateUnemployment("US-TX", 5000)),
            PayrollJourney.Statement(new DateOnly(2026, 6, 19), PayrollJourney.Earn(codes["REG"], 6000), StateUnemployment("US-CA", 6000)),
        ]);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form940, 2026, 0);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "form-940-schedule-a");

        // Assert
        var schedule = page.Page.Locator("[data-schedule='940-A']");

        await Assertions.Expect(schedule.Locator("tbody tr").First).ToContainTextAsync("2,000.00");
        await Assertions.Expect(schedule.Locator("tfoot")).ToContainTextAsync("30.00");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFigureOfAnEarlierYear_IsConfirmedBeforeTheFormIsMarkedAsFiled(string viewportName)
    {
        // Arrange: the reporting threshold of 2028 isn't known, so the filing uses that of 2027.
        var ids = await PayrollJourney.SeedAsync(_site, "old-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2028, 11, 17), PayrollJourney.Earn(codes["REG"], 3000)),
        ], profile => profile.WorkerType = PayWorkerType.Contractor);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form1099Nec, 2028, 0);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "old-figure-filing");
        await Assertions.Expect(page.Page.GetByText("the figure of 2027")).ToBeVisibleAsync();

        // Act: without the confirmation it stays a draft.
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Mark as filed" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("The filing uses values of an earlier year")).ToBeVisibleAsync();

        await page.Page.GetByLabel("I checked the figures taken from an earlier year").CheckAsync();
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Mark as filed" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        await Assertions.Expect(page.Page.GetByText("The filing is marked as filed.")).ToBeVisibleAsync();
    }

    private static PayStatementLine StateUnemployment(string state, decimal wages)
    {
        var line = PayrollJourney.Tax(state + "-SUI", state, wages, 0, PayLinePayer.Employer);

        line.TaxCategory = IncomeTaxCategories.Unemployment;

        return line;
    }
}
