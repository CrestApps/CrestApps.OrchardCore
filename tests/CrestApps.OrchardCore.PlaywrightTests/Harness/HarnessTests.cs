using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Harness;

/// <summary>
/// Proves the harness itself: the hosted site signs the administrator in, core admin pages pass the page checks at both
/// viewports, and a page records the problems a journey must fail on.
/// </summary>
public sealed class HarnessTests
{
    private readonly SiteFixture _site;

    public HarnessTests(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Orchard Core admin pages and the findings in their markup this repository does not own.
    /// </summary>
    public static TheoryData<string, string, string[]> AdminPages
    {
        get
        {
            var data = new TheoryData<string, string, string[]>();

            foreach (var viewport in Viewport.All)
            {
                // The dashboard has no page title.
                data.Add("Admin", viewport.Name, [PageAssert.AdminThemePhoneTitle]);

                // The feature groups are third-level headings under the page title, and the Visibility and Status filters
                // show no focus ring on the dark filter panel.
                data.Add("Admin/Features", viewport.Name, ["heading-order: h3#feature-group-title-", "focus-visible: button \"Visibility\"", "focus-visible: button \"Status\""]);

                data.Add("Admin/Settings/general", viewport.Name, []);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task AdminPage_PassesThePageChecks(string path, string viewportName, string[] upstreamFindings)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        var response = await page.GotoAsync(path);
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(path);

        // Assert
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        PageAssert.NoFindings(path, page, accessibility, ux, upstreamFindings);
    }

    [Fact]
    public async Task SignIn_ReachesTheAdminDashboard()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);

        // Act
        await page.SignInAsync(_site.UserName, _site.Password);
        var response = await page.GotoAsync("Admin");

        // Assert
        Assert.True(response?.Ok, $"The dashboard answered {response?.Status}.");
        Assert.DoesNotContain("/Login", page.Page.Url, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(page.Problems);
    }

    [Fact]
    public async Task FocusCheck_WaitsForTheRing_AndFailsOnlyTheControlWithoutOne()
    {
        // Arrange: a shadow that fades in as Bootstrap's does, an outline that grows in, a date input whose calendar button
        // is the browser's own, and a control that shows nothing.
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync("""
            <!DOCTYPE html>
            <html lang="en">
              <head>
                <title>Focus</title>
                <style>
                  button, input { outline: none; border: 1px solid #000; min-width: 48px; min-height: 48px; }
                  .fades { transition: box-shadow .3s ease-in-out .1s; }
                  .fades:focus, input:focus { box-shadow: 0 0 0 4px #0a58ca; }
                  .grows { outline: 0 solid #0a58ca; transition: outline-width .3s ease-in-out .1s; }
                  .grows:focus { outline-width: 4px; }
                </style>
              </head>
              <body>
                <h1>Focus</h1>
                <button type="button" class="fades">Fades in</button>
                <button type="button" class="grows" id="grows">Grows in</button>
                <label for="day">Day</label> <input type="date" id="day">
                <button type="button" id="bare">Bare</button>
              </body>
            </html>
            """);

        // Act
        var findings = await page.CheckAccessibilityAsync();

        // Assert
        var finding = Assert.Single(findings, finding => finding.StartsWith("focus-visible: ", StringComparison.Ordinal));
        Assert.StartsWith("focus-visible: button#bare", finding, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("desktop", "", false)]
    [InlineData("phone", "", false)]
    [InlineData("desktop", "width: 1600px", true)]
    [InlineData("phone", "width: 600px", true)]
    public async Task OverflowCheck_FailsAPageWiderThanItsViewport_NotATableThatScrollsOnItsOwn(string viewportName, string style, bool overflows)
    {
        // Arrange: a phone zooms out to fit a page that is too wide, so its window grows with the page.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await page.Page.SetContentAsync($"""
            <!DOCTYPE html>
            <html lang="en">
              <head><title>Overflow</title><meta name="viewport" content="width=device-width, initial-scale=1"></head>
              <body>
                <div style="overflow-x: auto"><div style="width: 3000px">Scrolls on its own</div></div>
                <div id="box" style="{style}">Box</div>
              </body>
            </html>
            """);

        // Act
        var findings = await page.CheckUxAsync();

        // Assert
        if (overflows)
        {
            Assert.StartsWith("horizontal-overflow: ", Assert.Single(findings), StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(findings);
        }
    }

    [Theory]
    [InlineData("<p>Due at 5:00 PM UTC</p>", true)]
    [InlineData("<select><option>5:00 PM UTC</option></select>", true)]
    [InlineData("<select name=\"Agreement.TimeZoneId\"><option selected>(GMT+00:00) UTC</option></select>", false)]
    [InlineData("<div class=\"bootstrap-select\"><select id=\"SiteTimeZone\"><option>UTC</option></select><button type=\"button\">UTC</button></div>", false)]
    [InlineData("<select name=\"TimeZoneId\"><option>UTC</option></select><p>Due at 5:00 PM UTC</p>", true)]
    public async Task UtcCheck_FailsATimeShownAsUtc_NotTheZoneChosenInATimeZonePicker(string body, bool found)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync($"""
            <!DOCTYPE html>
            <html lang="en"><head><title>Times</title></head><body>{body}</body></html>
            """);

        // Act
        var findings = await page.CheckUxAsync();
        var hidden = await page.Page.EvaluateAsync<int>("[...document.querySelectorAll('select, .bootstrap-select')].filter(el => getComputedStyle(el).display === 'none').length");

        // Assert: the pickers are shown again, too.
        Assert.Equal(found, findings.Any(finding => finding.StartsWith("utc-shown: ", StringComparison.Ordinal)));
        Assert.Equal(0, hidden);
    }

    [Fact]
    public async Task MissingPage_IsRecordedAsAProblem()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop);

        // Act
        await page.GotoAsync("Admin/this-page-does-not-exist");

        // Assert
        Assert.Contains(page.Problems, problem => problem.StartsWith("response: GET ", StringComparison.Ordinal) && problem.EndsWith(": 404", StringComparison.Ordinal));
    }
}
