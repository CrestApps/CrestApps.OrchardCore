using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A teacher looks up what was said in the forum of a course that came from Moodle.
/// </summary>
public sealed class MoodleArchiveJourneyTests
{
    // On a phone bootstrap-select lays the select of the browser over its own button, which never gets the focus.
    private static readonly string[] _selects = ["focus-visible: button \"All activities\"", "focus-visible: button \"All courses\""];

    private readonly SiteFixture _site;

    public MoodleArchiveJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ATopicOfAForum_IsFoundAndRead(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName);
        var page = journey.Page.Page;

        // Act 1: before the move there is nothing, and the page says where it comes from.
        await journey.Page.GotoAsync("Admin/learning/moodle-archive");
        await Expect(page.GetByText("A move from Moodle fills the archive.")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-archive-empty", _selects);

        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1", "ALL");
        await journey.ClickAsync("Answer the questions");
        await page.Locator("#moodle-archive, [data-moodle-question]:has-text('archive')").First.ScrollIntoViewIfNeededAsync();
        await journey.Page.ScreenshotAsync("moodle-archive-question");
        await journey.AnswerAsync();
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();

        // Act 2: everything that was kept.
        await journey.Page.GotoAsync("Admin/learning/moodle-archive");
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Mast" })).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-archive", _selects);

        // Act 3: one kind of activity, and then a word from a text.
        await journey.Page.GotoAsync("Admin/learning/moodle-archive?kind=forum");
        await Expect(page.GetByText("Forum: Questions and answers").First).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Mast" })).ToHaveCountAsync(0);
        await journey.Page.GotoAsync("Admin/learning/moodle-archive");
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Search titles, texts and file names" }).FillAsync("big truck");
        await page.Locator("#moodle-archive-filter button").ClickAsync();
        await Expect(page.GetByText("1 item / 1 item in total")).ToBeVisibleAsync();

        // Act 4: the topic with its answer.
        await journey.ClickAsync("Which license do I need?");
        await Expect(page.GetByText("For the big truck.")).ToBeVisibleAsync();
        await Expect(page.GetByText("Class B.")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-archive-topic");
        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.ReloadAsync(new() { WaitUntil = WaitUntilState.NetworkIdle });
        await journey.CheckAsync("moodle-archive-topic-dark");
    }
}
