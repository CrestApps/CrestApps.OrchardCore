using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// The federal returns of a year: the liability of each pay day on Schedule B, a farm worker on Form 943, an employer
/// told to file Form 944, and the correction forms an amendment shows.
/// </summary>
public sealed class FederalReturnsJourneyTests
{
    private readonly SiteFixture _site;

    public FederalReturnsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASemiweeklyEmployer_SeesScheduleB(string viewportName)
    {
        // Arrange: Cedar Co. of the instructions of Schedule B, with a bonus day in December.
        var ids = await PayrollJourney.SeedAsync(
            _site,
            "schb-" + viewportName,
            codes => new[] { (new DateOnly(2026, 10, 30), 8000m), (new DateOnly(2026, 11, 30), 8000m), (new DateOnly(2026, 12, 24), 3000m), (new DateOnly(2026, 12, 31), 8000m) }.Select(day => PayrollJourney.Statement(day.Item1, PayrollJourney.Earn(codes["REG"], day.Item2 * 4), IncomeTax(day.Item2 * 4, day.Item2))),
            configureEmployer: employer => employer.Registrations[0].DepositFrequency = DepositSchedules.SemiWeekly);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form941, 2026, 4);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "form-941-schedule-b");

        // Assert: four days and three months.
        var schedule = page.Page.Locator("[data-schedule='941-B']");

        await Assertions.Expect(schedule.Locator("tbody tr")).ToHaveCountAsync(7);
        await Assertions.Expect(schedule.Locator("tfoot")).ToContainTextAsync("27,000.00");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFarmWorker_IsSetOnTheProfile_AndIsOnForm943(string viewportName)
    {
        // Arrange
        var ids = await PayrollJourney.SeedAsync(_site, "farm-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 3, 13), PayrollJourney.Earn(codes["REG"], 12000), IncomeTax(12000, 3000)),
        ]);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/profiles/{ids.ProfileId}/edit", "farm-worker-profile");
        await page.Page.GetByLabel("Farm worker", new() { Exact = true }).CheckAsync();
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form943, 2026, 0);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "form-943");

        // Assert: March of the twelve months.
        await Assertions.Expect(page.Page.Locator("[data-schedule='Monthly'] tfoot")).ToContainTextAsync("3,000.00");

        // Its taxes have a row of their own.
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/liabilities?EmployerId={ids.EmployerId}&Year=2026", "farm-liabilities");
        await Assertions.Expect(page.Page.Locator("li, tr").GetByText("Withholding of farm workers").First).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AYearOfForm944_IsSetOnTheEmployer_AndForm941SaysSo(string viewportName)
    {
        // Arrange
        var ids = await PayrollJourney.SeedAsync(_site, "f944-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 2, 13), PayrollJourney.Earn(codes["REG"], 2000), IncomeTax(2000, 200)),
        ]);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employers/{ids.EmployerId}/edit", "employer-form-944");
        await page.Page.GetByLabel("Years filing Form 944").FillAsync("2026");
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form941, 2026, 1);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "form-941-of-a-944-filer");
        await Assertions.Expect(page.Page.GetByText("files Form 944").First).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnAmendment_ShowsFormW2c_AndForm941X(string viewportName)
    {
        // Arrange: both forms filed, then a pay of the quarter turns up.
        var ids = await PayrollJourney.SeedAsync(_site, "amend-" + viewportName, codes =>
        [
            PayrollJourney.Statement(new DateOnly(2026, 2, 13), PayrollJourney.Earn(codes["REG"], 2000), IncomeTax(2000, 200)),
        ]);
        var quarter = await FileAsync(await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.Form941, 2026, 1));
        var year = await FileAsync(await PayrollJourney.PrepareAsync(_site, ids, UnitedStatesTaxForms.FormW2, 2026, 0));

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var store = services.GetRequiredService<PayStatementStore>();
            var first = (await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(year)).People.Single();
            var regular = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync()).First(code => code.Code == "REG");
            var statement = PayrollJourney.Statement(new DateOnly(2026, 3, 13), PayrollJourney.Earn(regular, 1000), IncomeTax(1000, 150));

            statement.ItemId = global::OrchardCore.Entities.IdGenerator.GenerateId();
            statement.RunId = "journeyrun2" + viewportName;
            statement.Number = "amend-late-" + viewportName;
            statement.EmployerId = ids.EmployerId;
            statement.StaffMemberId = first.StaffMemberId;
            statement.ProfileId = ids.ProfileId;
            statement.Status = PayStatementStatus.Paid;
            statement.Currency = "USD";
            statement.Gross = 1000;
            statement.Snapshot = new PayStatementSnapshot { EmployeeName = first.Name };
            await store.CreateAsync(statement);

            return true;
        });

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act and assert: the wage statements.
        await AmendAsync(page, year);
        await PayrollJourney.CheckAsync(page, "form-w-2c");

        var correction = page.Page.Locator($"[data-schedule='{FederalCorrections.W2c}']");

        await Assertions.Expect(correction).ToContainTextAsync("2,000.00");
        await Assertions.Expect(correction).ToContainTextAsync("3,000.00");
        await Assertions.Expect(page.Page.Locator($"[data-schedule='{FederalCorrections.W3c}']")).ToBeVisibleAsync();

        // The quarter.
        await AmendAsync(page, quarter);
        await PayrollJourney.CheckAsync(page, "form-941-x");
        await Assertions.Expect(page.Page.Locator($"[data-schedule='{FederalCorrections.Form941X}'] tbody tr").Last).ToContainTextAsync("150.00");
    }

    private static async Task AmendAsync(SitePage page, string filingId)
    {
        await page.GotoAsync($"Admin/payroll/filings/{filingId}");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Amend", Exact = true }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private Task<string> FileAsync(string filingId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var filing = await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId);
            var result = await services.GetRequiredService<IPayrollFilingService>().MarkFiledAsync(filing, new DateOnly(2027, 1, 20), "J-1", new System.Security.Claims.ClaimsPrincipal());

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return filingId;
        });

    private static PayStatementLine IncomeTax(decimal wages, decimal amount)
    {
        var line = PayrollJourney.Tax(UnitedStatesTaxCodes.IncomeTax, "US", wages, amount);

        line.TaxCategory = IncomeTaxCategories.IncomeTax;

        return line;
    }
}
