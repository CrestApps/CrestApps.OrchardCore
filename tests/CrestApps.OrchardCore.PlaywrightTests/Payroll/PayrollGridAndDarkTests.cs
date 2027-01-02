using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// The payroll and payroll tax lists and forms on a site whose lists are grids, for a person whose device is in dark mode.
/// </summary>
public sealed class PayrollGridAndDarkTests
{
    private static readonly string[] _lists =
    [
        "payroll/pay-runs",
        "payroll/filings",
        "payroll/liabilities",
        "payroll/missing-taxes",
        "payroll/new-hires",
        "payroll/garnishments",
        "payroll/garnishment-limits",
        "payroll/tax-agencies",
        "payroll/tax-holidays",
        "payroll/state-pay-rules",
        "payroll/new-hire-rules",
        "payroll/tipped-occupations",
        "payroll/file-layouts",
        "payroll/file-schemas",
        "payroll/local-tax-codes",
        "payroll/records-of-employment",
        "payroll/setup/pay-codes",
        "payroll/setup/pay-schedules",
        "taxation/expected-taxes",
        "taxation/reciprocity-agreements",
        "taxation/withholding-certificates",
        "taxation/income-tax-rules",
        "taxation/tables",
        "taxation/tax-forms",
        "taxation/payroll-tax-coverage",
        "taxation/payroll-tax-updates",
    ];

    private static readonly string[] _forms =
    [
        "payroll/garnishment-limits/create",
        "payroll/tax-agencies/create",
        "payroll/file-layouts/create",
        "payroll/local-tax-codes/create",
        "payroll/setup/pay-codes/create",
        "payroll/year-end",
        "taxation/expected-taxes/create",
        "taxation/reciprocity-agreements/create",
        "taxation/withholding-certificates/create",
    ];

    private readonly SiteFixture _site;

    public PayrollGridAndDarkTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EveryListAndForm_IsReadable_AsAGridInDarkMode(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, PayrollConstants.Features.UnitedStates, PayrollConstants.Features.Canada, PayrollConstants.Features.Garnishments, "CrestApps.OrchardCore.Payroll.LocalTaxes");

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var settings = services.GetRequiredService<ISiteService>();
            var site = await settings.LoadSiteSettingsAsync();

            site.Properties["AdminSettings"] = new JsonObject { ["ListLayout"] = "Grid" };
            await settings.UpdateSiteSettingsAsync(site);
        });

        var ids = await PayrollJourney.SeedAsync(
            _site,
            "grid-" + viewportName,
            codes => [PayrollJourney.Statement(new DateOnly(2026, 3, 13), PayrollJourney.Earn(codes["REG"], 2000, 80, 25), PayrollJourney.Tax("US-FIT", "US", 2000, 200))],
            tenant: tenant.Name);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, "US-941", 2026, 1, tenant.Name);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert
        var problems = new List<string>();

        foreach (var path in _lists.Concat(_forms).Append($"payroll/filings/{filingId}").Append($"payroll/employers/edit/{ids.EmployerId}").Append($"payroll/employees/edit/{ids.ProfileId}"))
        {
            var response = await page.GotoPrivateAsync("Admin/" + path);

            if (response?.Ok != true)
            {
                problems.Add($"{path} answered {response?.Status}.");

                continue;
            }

            await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");

            try
            {
                await PayrollJourney.CheckAsync(page, "dark-" + path.Replace('/', '-').Replace(ids.EmployerId, "id").Replace(ids.ProfileId, "id").Replace(filingId, "id"));
            }
            catch (Exception exception)
            {
                problems.Add(exception.Message);
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}
