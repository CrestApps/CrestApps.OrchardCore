using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A state's quarterly return: its recipe adds it, a draft shows every line, and a line the records can't tell is typed.
/// </summary>
public sealed class StateReturnsJourneyTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public StateReturnsJourneyTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACombinedReturn_IsPrepared_AndItsMissingLinesAreTyped(string viewportName)
    {
        // Arrange: 9,000.00 of wages, of which 7,000.00 are below the wage base, for an employer the state gave 3.4%.
        await using var page = await _payroll.OpenAsync(viewportName);

        await _payroll.AddRulesAsync("PayrollTaxFormsUSIL");
        await _payroll.ChangeCompanyAsync(employer =>
        {
            employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US", AccountId = "12-3456789" }, new EmployerTaxRegistration { Jurisdiction = "US-IL", AccountId = "1234567" }];
            employer.TaxValues = [new EmployerTaxValue { TaxCode = "US-IL-SUI", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 3.4m }] }];
        });

        // Each size reads a year of its own, so one doesn't add to the other's wages.
        var year = viewportName == Viewport.All[0].Name ? 2026 : 2027;
        var person = await _payroll.AddPersonAsync("Lee " + viewportName);
        var unemployment = PayrollJourney.Tax("US-IL-SUI", "US-IL", 7000, 238, PayLinePayer.Employer);

        unemployment.SubjectWages = 9000;
        unemployment.TaxCategory = IncomeTaxCategories.Unemployment;
        await _payroll.AddStatementAsync(person, "Lee " + viewportName, new DateOnly(year, 2, 20), 9000, unemployment);

        var filingId = await _payroll.InTenantAsync(async services =>
        {
            var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(_payroll.EmployerId);
            var result = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, "US-IL-UI340", year, 1, new System.Security.Claims.ClaimsPrincipal());

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Filing.ItemId;
        });

        // Act
        await page.GotoAsync($"Admin/payroll/filings/{filingId}");

        // Assert: the wages above the base, and the tax at the employer's rate.
        await Assertions.Expect(page.Page.GetByText("2,000.00").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("238.00").First).ToBeVisibleAsync();
        await page.CheckAsync("state-return");

        // The penalty is typed, and the total follows.
        await page.Page.Locator("#typedBox").SelectOptionAsync("filing:6B");
        await page.Page.Locator("#typedAmount").FillAsync("50");
        await page.Page.Locator("#typedReason").FillAsync("Filed late");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save amount" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("288.00").First).ToBeVisibleAsync();
        await page.CheckAsync("state-return-typed");
    }
}
