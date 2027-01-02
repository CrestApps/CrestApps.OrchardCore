using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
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

        await page.GotoPrivateAsync("Admin/payroll/company");

        var industry = page.Page.GetByLabel("Industry code (NAICS)");
        var county = page.Page.GetByLabel("Texas county code");

        // Act: a code that is too short.
        await industry.FillAsync("54");
        await county.FillAsync("201");
        await page.SubmitAsync("Save");

        // Assert
        await Assertions.Expect(page.Page.Locator(".text-danger, .validation-summary-errors", new() { HasText = "six digits" }).First).ToBeVisibleAsync();
        await page.CheckAsync("employer-wage-file-codes-refused");

        // Act: the right codes.
        await industry.FillAsync("541511");
        await county.FillAsync("201");
        await page.Page.GetByLabel("Texas employees outside that county").FillAsync("3");
        await page.SubmitAsync("Save");
        await page.GotoPrivateAsync("Admin/payroll/company");

        // Assert
        await Assertions.Expect(industry).ToHaveValueAsync("541511");
        await Assertions.Expect(county).ToHaveValueAsync("201");
        await Assertions.Expect(page.Page.GetByLabel("Texas employees outside that county")).ToHaveValueAsync("3");
        await industry.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("employer-wage-file-codes");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheSocialSecuritySignaturePin_IsChecked_KeptHidden_AndRemoved(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await page.GotoPrivateAsync("Admin/payroll/company");

        var pin = page.Page.Locator("input[name$='SsaSignaturePin.Value']");

        // Act: a wrong check digit, then the specification's own example.
        await pin.FillAsync("S-123456-4");
        await page.SubmitAsync("Save");
        await Assertions.Expect(page.Page.Locator(".text-danger, .validation-summary-errors", new() { HasText = "signature PIN" }).First).ToBeVisibleAsync();
        await pin.FillAsync("S-123456-6");
        await page.SubmitAsync("Save");
        await page.GotoPrivateAsync("Admin/payroll/company");

        // Assert: it is saved, and never shown again.
        await Assertions.Expect(page.Page.GetByText("A PIN is saved.")).ToBeVisibleAsync();
        await Assertions.Expect(pin).ToHaveValueAsync(string.Empty);
        Assert.DoesNotContain("123456-6", await page.Page.ContentAsync(), StringComparison.Ordinal);
        await pin.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("employer-signature-pin");

        // Act: removed.
        await page.Page.GetByLabel("Remove the PIN").CheckAsync();
        await page.SubmitAsync("Save");
        await page.GotoPrivateAsync("Admin/payroll/company");

        // Assert
        await Assertions.Expect(page.Page.GetByText("A PIN is saved.")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AMichiganCitysTax_ShowsHowMuchAnotherCitysTaxTakesOff_AndRefusesMoreThanAll(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesMichigan2027");

        var id = await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync()).First(rule => rule.TaxCode == "US-MI-FLINT-R").ItemId);

        await page.GotoPrivateAsync("Admin/taxation/income-tax-rules/edit/" + id);

        var most = page.Page.GetByLabel("Most the other place's tax takes off (%)", new() { Exact = true });

        // Assert
        await Assertions.Expect(page.Page.GetByLabel("Residents who work in another state or city", new() { Exact = true })).ToHaveValueAsync("Difference");
        await Assertions.Expect(most).ToHaveValueAsync("50");
        await most.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("income-tax-rule-other-city");

        // Act: more than the whole tax, then the right share.
        await most.FillAsync("150");
        await page.SubmitAsync("Save");
        await Assertions.Expect(page.Page.Locator(".text-danger, .validation-summary-errors", new() { HasText = "percent from 0 to 100" }).First).ToBeVisibleAsync();
        await most.FillAsync("50");
        await page.SubmitAsync("Save");

        // Assert
        Assert.Equal(50m, await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync()).First(rule => rule.ItemId == id).ResidentCreditMaximumShare));
    }

    [Fact]
    public async Task TheNorthernMarianasIncomeTax_ShowsTheTaxThatLowersIt_OnItsRule()
    {
        await using var page = await _payroll.OpenAsync(Viewport.All[0].Name);

        await _payroll.AddRulesAsync("IncomeTaxUnitedStatesFederal2027", "IncomeTaxUnitedStatesNorthernMarianaIslands2027");

        var id = await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync()).First(rule => rule.TaxCode == "US-MP-SIT").ItemId);

        await page.GotoPrivateAsync("Admin/taxation/income-tax-rules/edit/" + id);

        var credited = page.Page.GetByLabel("Lowered by the taxes", new() { Exact = true });

        await Assertions.Expect(credited).ToHaveValueAsync("US-MP-WST");
        await credited.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("income-tax-rule-lowered-by");
        await page.SubmitAsync("Save");
        Assert.Equal(["US-MP-WST"], await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync()).First(rule => rule.ItemId == id).CreditedTaxCodes));
    }
}
