using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager uploads two course backups, looks at what a move would do, starts it, and repeats a part of it.
/// </summary>
public sealed class MoodleRunJourneyTests
{
    private readonly SiteFixture _site;

    public MoodleRunJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task CourseBackups_AreMoved_AfterADryRun(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName);
        var page = journey.Page.Page;

        // Act 1: the backups.
        await journey.Page.GotoAsync("Admin/learning/moodle");
        await journey.CheckAsync("moodle-moves-empty");
        await journey.ClickAsync("Add course backups");
        await journey.CheckAsync("moodle-move-create");
        await journey.UploadAsync("FORK-1", "FIRE");
        await Expect(page.GetByText("Forklift basics").First).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-move-sources");

        // Act 2: a dry run needs no answers and writes nothing.
        await journey.ClickAsync("Start dry run");
        await journey.WaitForRunAsync();
        await Expect(page.Locator("[data-moodle-run-state]")).ToContainTextAsync("Nothing was written");
        await journey.CheckAsync("moodle-run-dry");
        await journey.Page.GotoAsync("Admin/Contents/ContentItems");
        await Expect(page.GetByText("Forklift basics")).ToHaveCountAsync(0);

        // Act 3: a run asks for the open answer first.
        await journey.Page.GotoAsync("Admin/learning/moodle");
        await page.GetByRole(AriaRole.Link, new() { Name = "Open", Exact = true }).Or(page.GetByRole(AriaRole.Button, new() { Name = "Open", Exact = true })).First.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await Expect(page.Locator(".message-error, .alert-danger").First).ToContainTextAsync("questions have no answer yet");
        await journey.AnswerAsync();

        // Act 4: the run.
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();
        await journey.CheckAsync("moodle-run");
        await page.GetByRole(AriaRole.Button, new() { Name = "Repeat 'People'" }).ClickAsync();
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();
        await journey.Page.GotoAsync("Admin/Contents/ContentItems");
        await Expect(page.GetByText("Forklift basics").First).ToBeVisibleAsync();

        await journey.Page.GotoAsync("Admin/learning/moodle");
        await journey.CheckAsync("moodle-moves");
    }
}
