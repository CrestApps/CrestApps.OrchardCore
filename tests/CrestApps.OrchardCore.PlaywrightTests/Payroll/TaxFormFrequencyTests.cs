using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A payroll tax form that is filed for some quarters, by employers who deposit on some schedules: both are kept on the
/// form, and preparing it for another quarter says that the employer isn't expected to file it.
/// </summary>
public sealed class TaxFormFrequencyTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public TaxFormFrequencyTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFormForSomeQuarters_IsKept_AndSaysSoWhenPreparedForAnother(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);
        var formId = await _payroll.InTenantAsync(async services =>
            (await services.GetRequiredService<ITaxFormManager>().ListBySourceAsync(PayrollConstants.TaxFormSource)).Single(form => form.Name == UnitedStatesTaxForms.Form941).ItemId);

        // Act
        await page.GotoAsync("Admin/taxation/tax-forms/edit/" + formId);
        await page.Page.GetByLabel("Filed by employers who deposit").SelectOptionAsync(["Monthly", "Quarterly"]);
        await page.Page.GetByLabel("Filed for quarters").SelectOptionAsync(["1", "2", "3"]);
        await CheckAsync(page, "payroll-tax-form-frequency");
        await page.SubmitAsync("Save");

        // Assert
        await page.GotoAsync("Admin/taxation/tax-forms/edit/" + formId);
        await Assertions.Expect(page.Page.GetByLabel("Filed for quarters")).ToHaveValuesAsync(["1", "2", "3"]);
        await Assertions.Expect(page.Page.GetByLabel("Filed by employers who deposit").Locator("option:checked")).ToHaveCountAsync(2);

        await page.GotoPrivateAsync("Admin/payroll/filings");
        await page.Page.Locator("#form").SelectOptionAsync(UnitedStatesTaxForms.Form941);
        await page.Page.Locator("#prepareYear").FillAsync((_payroll.Today.Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.Page.Locator("#quarter").SelectOptionAsync("4");
        await page.SubmitAsync("Prepare");
        await page.Page.WaitForURLAsync(new Regex("/payroll/filings/"));
        await Assertions.Expect(page.Page.Locator(".message-warning")).ToContainTextAsync("isn't expected to file this form");
        await CheckAsync(page, "payroll-filing-not-expected");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
