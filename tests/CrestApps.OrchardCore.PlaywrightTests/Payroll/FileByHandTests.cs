using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Form 941 filed by hand: the filing's page hands over its file, the agency's answer and confirmation number are
/// recorded on it, and it is filed.
/// </summary>
public sealed class FileByHandTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public FileByHandTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFiling_IsFiledByHand_AndKeepsItsFileAndConfirmation(string viewportName)
    {
        // Arrange: pay of a past quarter for each width.
        await using var page = await _payroll.OpenAsync(viewportName);
        var name = "Ira Stone " + viewportName;
        var quarter = viewportName == "desktop" ? 1 : 2;
        var year = _payroll.Today.Year - 1;

        await _payroll.InTenantAsync(async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();

            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id == TaxationConstants.Feature.EFiling), force: true);
        });
        await _payroll.AddStatementAsync(await _payroll.AddPersonAsync(name), name, new DateOnly(year, quarter * 3, 5), 5000, new PayStatementLine
        {
            Type = PayLineType.Tax,
            TaxCode = UnitedStatesTaxCodes.IncomeTax,
            TaxCategory = IncomeTaxCategories.IncomeTax,
            Jurisdiction = "US",
            Payer = PayLinePayer.Employee,
            TaxableWages = 5000,
            Amount = 400,
        });

        var filingId = await _payroll.InTenantAsync(async services =>
        {
            var employer = await services.GetRequiredService<CrestApps.OrchardCore.Payroll.Services.IEmployerManager>().FindByIdAsync(_payroll.EmployerId);
            var result = await services.GetRequiredService<CrestApps.OrchardCore.Payroll.Services.IPayrollFilingService>().PrepareAsync(employer, UnitedStatesTaxForms.Form941, year, quarter, null);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Filing.ItemId;
        });

        // Act
        await page.GotoPrivateAsync("Admin/payroll/filings/" + filingId);

        var card = page.Page.Locator("[data-e-filing]");

        await Assertions.Expect(card).ToBeVisibleAsync();
        await CheckAsync(page, "payroll-filing-e-filing");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();

        // Back on the filing, whose file is there to take to the agency's site.
        await page.Page.WaitForURLAsync(new Regex("/payroll/filings/" + filingId));

        var download = card.GetByRole(AriaRole.Link, new() { Name = "Download" });

        page.ExpectDownload(await download.EvaluateAsync<string>("link => link.href"));

        var file = await page.Page.RunAndWaitForDownloadAsync(() => download.ClickAsync());

        Assert.Equal($"US-941-{year}-Q{quarter}.json", file.SuggestedFilename);

        await card.GetByLabel("Confirmation number").FillAsync("IRS-" + quarter);
        await CheckAsync(page, "payroll-filing-e-filing-answer");
        await card.GetByRole(AriaRole.Button, new() { Name = "Record the answer" }).ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync(new Regex("/payroll/filings/" + filingId));
        await Assertions.Expect(card).ToContainTextAsync("Accepted");
        await Assertions.Expect(page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Amend" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("IRS-" + quarter).First).ToBeVisibleAsync();
        await CheckAsync(page, "payroll-filing-e-filing-filed");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
