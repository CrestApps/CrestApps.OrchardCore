using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager reads what a move did, checks off what was left to do, and prints the summary for the owner.
/// </summary>
public sealed class MoodleReportJourneyTests
{
    // On a phone bootstrap-select lays the select of the browser over its own button, which never gets the focus.
    private static readonly string[] _selects = ["focus-visible: button \"Quiz attempts\"", "focus-visible: button \"Any outcome\"", "focus-visible: button \"All courses\""];

    private readonly SiteFixture _site;

    public MoodleReportJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheReport_IsRead_CheckedOff_AndSummedUp(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName);
        var page = journey.Page.Page;
        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1", "FIRE", "ALL");
        await journey.ClickAsync("Answer the questions");
        await journey.AnswerAsync();
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();

        // Act 1: the report, and a thing that is done.
        await journey.ClickAsync("Show report");
        await journey.CheckAsync("moodle-report");
        var todo = page.Locator("[data-moodle-todo]:visible").First;
        await todo.CheckAsync();
        await Expect(page.Locator("[data-moodle-todo-progress]")).ToContainTextAsync("1 of ");
        await Expect(todo).ToBeEnabledAsync();
        await page.ReloadAsync(new() { WaitUntil = WaitUntilState.NetworkIdle });
        await Expect(page.Locator("[data-moodle-todo]:checked")).ToHaveCountAsync(1);

        // Act 2: the records behind a number, and their file.
        await page.Locator("[data-moodle-kind='quiz_attempts'] a").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(page.GetByText("The answers of the attempt stay in Moodle.").First).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-records", _selects);
        Assert.Contains("quiz_attempts", await File.ReadAllTextAsync(await journey.DownloadAsync("Download as CSV file"), TestContext.Current.CancellationToken), StringComparison.Ordinal);

        // Act 3: the page for the owner.
        await page.GoBackAsync();
        await journey.ClickAsync("Show summary for the owner");
        await Expect(page.Locator(".moodle-summary")).ToContainTextAsync("things to finish by hand are done");
        await journey.CheckAsync("moodle-summary");
    }
}
