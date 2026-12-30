using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// What the state wage files ask of the company is entered on its page: a code of the wrong length is refused with a
/// message, and the right ones are kept.
/// </summary>
public sealed class EmployerWageFileFieldsTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public EmployerWageFileFieldsTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheCodesOfTheWageFiles_AreChecked_AndKept(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await page.GotoAsync($"Admin/payroll/employers/edit/{_payroll.EmployerId}");

        var industry = page.Page.GetByLabel("Industry code (NAICS)");
        var county = page.Page.GetByLabel("Texas county code");
        var save = page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true });

        // Act: a code that is too short.
        await industry.FillAsync("54");
        await county.FillAsync("201");
        await save.ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.Locator(".text-danger, .validation-summary-errors", new() { HasText = "six digits" }).First).ToBeVisibleAsync();
        await page.CheckAsync("employer-wage-file-codes-refused");

        // Act: the right codes.
        await industry.FillAsync("541511");
        await county.FillAsync("201");
        await page.Page.GetByLabel("Texas employees outside that county").FillAsync("3");
        await save.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.GotoAsync($"Admin/payroll/employers/edit/{_payroll.EmployerId}");

        // Assert
        await Assertions.Expect(industry).ToHaveValueAsync("541511");
        await Assertions.Expect(county).ToHaveValueAsync("201");
        await Assertions.Expect(page.Page.GetByLabel("Texas employees outside that county")).ToHaveValueAsync("3");
        await industry.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("employer-wage-file-codes");
    }
}
