using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A new year's rules are found, reviewed and added on Payroll tax updates, Payroll tax coverage then has nothing
/// missing, and a figure someone changed on the site is shown and kept.
/// </summary>
public sealed class AddNewYearTests : IClassFixture<PayrollSiteFixture>
{
    private readonly PayrollSiteFixture _payroll;

    public AddNewYearTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    // A jurisdiction of its own at each width, since the first one adds its rules to the site.
    public static TheoryData<string, string> Viewports => new() { { Viewport.Desktop.Name, "US" }, { Viewport.Phone.Name, "US-GA" } };

    public static TheoryData<string> ViewportNames => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheNewYearsRules_AreAdded_AndAChangeMadeHereIsKept(string viewportName, string jurisdiction)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        var set = jurisdiction == "US" ? "united-states-2027" : jurisdiction.ToLowerInvariant() + "-2027";

        // Act: nothing is on the site yet.
        await page.GotoAsync("Admin/taxation/payroll-tax-coverage?year=2027");
        await Assertions.Expect(Row(page, jurisdiction)).ToContainTextAsync("a rule is missing");
        await page.CheckAsync("payroll-tax-coverage-missing");

        await page.GotoAsync("Admin/taxation/payroll-tax-updates?show=all");
        await page.CheckAsync("payroll-tax-updates");
        await page.GotoAsync($"Admin/taxation/payroll-tax-updates/{set}");
        await Assertions.Expect(page.Page.Locator("[data-updates-new] li").First).ToBeVisibleAsync();
        await page.CheckAsync("payroll-tax-updates-review");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add rules" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText($"The rules of {(jurisdiction == "US" ? "United States" : "Georgia")} for 2027 are on this site.")).ToBeVisibleAsync();

        // Assert
        await page.GotoAsync("Admin/taxation/payroll-tax-coverage?year=2027");
        await Assertions.Expect(Row(page, jurisdiction)).ToContainTextAsync("A rule for every tax everyone owes");
        await page.CheckAsync("payroll-tax-coverage");

        // A rate changed here is shown beside the shipped one, and stays.
        var code = jurisdiction == "US" ? "US-SS-EE" : "US-GA-SUI";

        await _payroll.InTenantAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
            var rule = (await rules.ListAsync()).First(rule => rule.TaxCode == code && rule.EffectiveFrom.Year == 2027);

            rule.WageBase = 12345m;
            await rules.UpdateAsync(rule);
        });
        await page.GotoAsync($"Admin/taxation/payroll-tax-updates/{set}");
        await Assertions.Expect(page.Page.Locator("[data-updates-different]")).ToContainTextAsync("12345");
        await page.CheckAsync("payroll-tax-updates-different");
    }

    [Theory]
    [MemberData(nameof(ViewportNames))]
    public async Task TheListsPayrollWorksFrom_AreOffered_AndAChangeMadeHereIsKeptUntilItIsChecked(string viewportName)
    {
        // Arrange
        await using var page = await _payroll.OpenAsync(viewportName);

        // A list a migration added is the same as what ships.
        await _payroll.InTenantAsync(async services =>
        {
            var sources = services.GetServices<IShippedTaxRecordSource>().ToList();

            var changes = new List<string>();

            Assert.Equal(9, sources.Count);

            foreach (var source in sources)
            {
                var set = await source.CompareAsync();

                Assert.NotEmpty(set.Entries);
                changes.AddRange(set.Entries.Where(entry => entry.State != ShippedIncomeTaxState.Same).Select(entry => $"{source.Id} {entry.Name}: {entry.State} {string.Join(", ", entry.Differences)}"));
            }

            Assert.True(changes.Count == 0, string.Join('\n', changes));

            // As after an update that brings a new rule, on a site that changed another.
            var rules = services.GetRequiredService<INewHireReportingRuleManager>();
            var all = await rules.ListAsync();
            var changed = all.First(rule => rule.Jurisdiction == "US-CA");

            changed.Days = 3;
            await rules.UpdateAsync(changed);
            await rules.DeleteAsync(all.First(rule => rule.Jurisdiction == "US-GA"));
        });

        // Act
        await page.GotoAsync("Admin/taxation/payroll-tax-updates");

        var row = Row(page, "New hire rules (United States)");

        await Assertions.Expect(row).ToContainTextAsync("1 to add");
        await Assertions.Expect(row).ToContainTextAsync("1 different on this site");
        await Assertions.Expect(Row(page, "Tax agencies (United States)")).ToContainTextAsync("Up to date");
        await page.CheckAsync("payroll-tax-updates-lists");
        await row.GetByRole(AriaRole.Link, new() { Name = "Review" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-updates-new] li")).ToContainTextAsync("US-GA");
        await Assertions.Expect(page.Page.Locator("[data-updates-different]")).ToContainTextAsync("Days");
        await page.CheckAsync("payroll-tax-updates-list-review");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add records" }).ClickAsync();

        // Assert: the new one is there, and the changed one stays until someone checks it.
        await Assertions.Expect(page.Page.GetByText("The update of 'New hire rules (United States)' is on this site.")).ToBeVisibleAsync();
        await Assertions.Expect(row).ToContainTextAsync("1 different on this site");
        await Assertions.Expect(row).Not.ToContainTextAsync("to add");
        await row.GetByRole(AriaRole.Link, new() { Name = "Review" }).ClickAsync();
        await page.Page.GetByLabel("Use the shipped version of US-CA").CheckAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Use checked versions" }).ClickAsync();
        await Assertions.Expect(row).ToContainTextAsync("Up to date");
    }

    private static ILocator Row(SitePage page, string jurisdiction)
        => page.Page.Locator("li.list-group-item, tbody tr", new() { Has = page.Page.GetByText(jurisdiction, new() { Exact = true }) }).First;
}
