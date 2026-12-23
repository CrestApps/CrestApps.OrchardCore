using CrestApps.OrchardCore.Testing.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// The assertion every journey ends a page with: no script errors or failed requests, and no accessibility or UX finding
/// in markup this repository owns. Findings in upstream markup are written to the test output and left out.
/// </summary>
public static class PageAssert
{
    /// <summary>
    /// The finding of a page with no visible first-level heading.
    /// </summary>
    public const string AdminThemePhoneTitle = "one-h1: page: 0 visible h1 headings";

    /// <summary>
    /// The finding of the close button of Orchard Core's own notification, which its themes show after an action in
    /// <c>.oc-notify-toast-container</c>. A small close button anywhere else, a toast of this repository included, still
    /// fails the page.
    /// </summary>
    public const string NotificationClose = "target-size: .oc-notify-toast-container button.btn-close";

    /// <summary>
    /// Fails when the page recorded a problem or the checks found something in this repository's markup.
    /// </summary>
    /// <param name="name">The page's name in the message, such as its path.</param>
    /// <param name="page">The page.</param>
    /// <param name="accessibility">The findings of <see cref="SitePage.CheckAccessibilityAsync"/>.</param>
    /// <param name="ux">The findings of <see cref="SitePage.CheckUxAsync"/>.</param>
    /// <param name="moreUpstreamFindings">More starts of findings in upstream markup this page is known to have.</param>
    public static void NoFindings(string name, SitePage page, IReadOnlyList<string> accessibility, IReadOnlyList<string> ux, IEnumerable<string> moreUpstreamFindings = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        // Any page can show a notification, in every theme.
        List<string> upstreamStarts = [NotificationClose, .. moreUpstreamFindings ?? []];

        if (page.Viewport.IsMobile)
        {
            // Orchard Core's admin theme shows the page title as plain text at phone width, so no first-level heading is
            // visible there; the desktop run of the same page still fails a page without one.
            upstreamStarts.Add(AdminThemePhoneTitle);
        }

        var findings = accessibility.Concat(ux).ToList();
        var upstream = findings.Where(finding => AccessibilityChecker.IsUpstream(finding, upstreamStarts)).ToList();

        foreach (var finding in upstream)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{name} ({page.Viewport}): upstream: {finding}");
        }

        var ours = page.Problems.Concat(findings.Except(upstream)).ToList();

        Assert.True(ours.Count == 0, $"{name} ({page.Viewport}):{Environment.NewLine}{string.Join(Environment.NewLine, ours)}");
    }
}
