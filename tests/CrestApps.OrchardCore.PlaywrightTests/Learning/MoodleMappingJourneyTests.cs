using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager says what the people, roles and courses of Moodle become, and takes the answers to another site.
/// </summary>
public sealed class MoodleMappingJourneyTests
{
    private readonly SiteFixture _site;

    public MoodleMappingJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheQuestions_AreAnswered_Downloaded_AndTakenFromTheFile(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName);
        var page = journey.Page.Page;
        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1", "FIRE");

        // Act 1: the questions.
        await journey.ClickAsync("Answer the questions");
        await journey.CheckAsync("moodle-questions");
        await journey.AnswerAsync();
        await Expect(page.GetByText("Answers were saved last on")).ToBeVisibleAsync();

        // Act 2: the answers are downloaded, changed, and taken from the file again.
        await journey.ClickAsync("Change the answers");
        var file = await journey.DownloadAsync("Download the answers");
        var names = page.GetByLabel("User names of new users");
        await names.SelectOptionAsync(new SelectOptionValue { Label = "The email" });
        await journey.ClickAsync("Save");
        await journey.ClickAsync("Change the answers");
        await Expect(names).ToHaveValueAsync("email");
        await journey.OpenMenuAsync("Take answers from a file");
        await page.Locator("#moodle-answers-import.show input[type='file']").SetInputFilesAsync(file);

        // The button is behind the dialog, which keeps the focus.
        await journey.CheckAsync("moodle-answers-import", "focus-visible: a \"Cancel\"");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save the answers" }).ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await journey.Page.GotoAsync("Admin/learning/moodle");
        await journey.CheckAsync("moodle-moves-answered");
    }
}
