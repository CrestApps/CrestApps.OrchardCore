using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager compares the site with Moodle after a move, accepts what differs, and signs the move off.
/// </summary>
public sealed class MoodleComparisonJourneyTests
{
    private const string Reason = "The learner left the company after the move.";

    // On a phone bootstrap-select lays the select of the browser over its own button, which never gets the focus.
    private static readonly string[] _openSelects = ["focus-visible: button \"Open\"", "focus-visible: button \"All kinds\"", "focus-visible: button \"All courses\""];
    private static readonly string[] _acceptedSelects = ["focus-visible: button \"Accepted\"", "focus-visible: button \"All kinds\"", "focus-visible: button \"All courses\""];

    private readonly SiteFixture _site;

    public MoodleComparisonJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ADifference_IsFound_Accepted_AndSignedOff(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName);
        var page = journey.Page.Page;
        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1");
        var move = page.Url;
        await journey.ClickAsync("Answer the questions");
        await journey.AnswerAsync();
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();

        // Act 1: somebody disables a learner here, and the comparison finds it.
        await journey.Page.GotoAsync("Admin/Users/Index?q=bruno");
        await journey.ClickAsync("Actions");
        await page.GetByText("Disable", new() { Exact = true }).Locator("visible=true").First.ClickAsync();
        await journey.ConfirmAsync();
        await page.GotoAsync(move);
        await journey.CheckAsync("moodle-move-before-comparison");
        await journey.ClickAsync("Compare with Moodle");
        await Expect(page.GetByText("is still open")).ToBeVisibleAsync(new() { Timeout = 90_000 });
        await journey.CheckAsync("moodle-comparison");

        // Act 2: the difference is looked at, and accepted with a reason.
        await journey.ClickAsync("Show the differences");
        await Expect(page.GetByText("May sign in")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-differences", _openSelects);
        await page.Locator("input[name='itemIds']").First.CheckAsync();
        await journey.ClickAsync("Accept the ticked ones");
        await journey.CheckAsync("moodle-differences-accept");
        await page.GetByLabel("Why is this fine?").FillAsync(Reason);
        await journey.ClickAsync("Accept");
        await Expect(page.GetByText("One difference is accepted.")).ToBeVisibleAsync();
        await page.GotoAsync(page.Url.Split('?')[0] + "?state=Accepted");
        await Expect(page.GetByText(Reason)).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-differences-accepted", _acceptedSelects);
        await journey.ClickAsync("Back");

        // Act 3: samples are looked at by hand.
        await journey.OpenMenuAsync("Look at samples");
        await Expect(page.Locator("[data-moodle-sample]")).ToHaveCountAsync(10);
        await journey.CheckAsync("moodle-samples");
        await journey.ClickAsync("Back");

        // Act 4: the signature, and the document.
        await journey.ClickAsync("Sign off");
        await journey.CheckAsync("moodle-sign-off");
        await page.GetByLabel("Full name").FillAsync("Dana Reed");
        await page.GetByLabel("Note").FillAsync("Ten samples were looked at by hand.");
        await journey.ClickAsync("Sign off");
        await Expect(page.Locator(".moodle-document")).ToContainTextAsync(Reason);
        await Expect(page.Locator(".moodle-document")).ToContainTextAsync("Dana Reed");
        await journey.CheckAsync("moodle-signed-document");
    }
}
