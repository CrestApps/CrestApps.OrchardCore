using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// A repeatable WCAG 2.2 AA check of the PSA pages with the repository's scripted checker
/// (<see cref="AccessibilityChecker"/>). What the script can't decide is checked by hand and listed in
/// <c>docs/engineering/psa/accessibility.md</c>.
/// </summary>
public sealed class PsaAccessibilityTests
{
    // The close button of Orchard Core's notifications, which any page can show, is smaller than a target may be.
    private static readonly string[] _moreUpstreamFindings = ["target-size: .oc-notify-toast-container button.btn-close"];

    private readonly PsaSiteFixture _site;

    public PsaAccessibilityTests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("Admin/psa/get-started")]
    [InlineData("Admin/Settings/psa")]
    [InlineData("Admin/tickets")]
    [InlineData("Admin/tickets/templates")]
    [InlineData("Admin/tickets/recurring")]
    [InlineData("Admin/tickets/escalations")]
    [InlineData("Admin/agreements")]
    [InlineData("Admin/projects")]
    [InlineData("Admin/resource-planning")]
    [InlineData("Admin/resource-planning/allocations")]
    [InlineData("Admin/time/approvals")]
    [InlineData("Admin/commerce/billing-review")]
    [InlineData("Admin/commerce/unbilled-charges")]
    [InlineData("Admin/invoices")]
    [InlineData("Admin/assets")]
    [InlineData("Admin/expenses/reports")]
    [InlineData("Admin/my-work/expenses")]
    [InlineData("Admin/Reports/view/psa-kpis")]
    [InlineData("Admin/psa/insights")]
    [InlineData("Admin/integrations/rmm/alerts")]
    [InlineData("Admin/purchase-orders")]
    [InlineData("Admin/work-orders")]
    [InlineData("Admin/dispatch/board")]
    [InlineData("portal")]
    public async Task Page_MeetsTheCheckedWcagRules(string path)
    {
        // Arrange
        await using var page = await _site.OpenAsync();

        // Act
        var response = await page.GotoAsync(path);
        var findings = await page.CheckAccessibilityAsync();

        // Assert
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");

        // Findings in markup this repository doesn't own are listed in docs/engineering/psa/accessibility.md, reported here, and
        // left out of the assertion.
        var upstream = findings.Where(finding => AccessibilityChecker.IsUpstream(finding, _moreUpstreamFindings)).ToList();
        var ours = findings.Except(upstream).ToList();

        foreach (var finding in upstream)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{path}: upstream: {finding}");
        }

        Assert.True(ours.Count == 0, $"{path}:{Environment.NewLine}{string.Join(Environment.NewLine, ours)}");
    }
}
