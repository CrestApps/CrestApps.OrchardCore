using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Theming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using YesSql;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager opens old addresses after a move, reads an old quiz attempt, works on the new site, and then brings
/// a newer package of the Moodle that is still in use.
/// </summary>
public sealed class MoodleLaterPackageJourneyTests
{
    private const string Course = "2";

    // On a phone bootstrap-select lays the select of the browser over its own button, which never gets the focus.
    private static readonly string[] _selects = ["focus-visible: button"];

    private readonly SiteFixture _site;

    public MoodleLaterPackageJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task OldAddresses_OldAttempts_AndANewerPackage(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName, MoodleConstants.AddressesFeature, LearningConstants.Features.LearnerPages, SkillsConstants.Features.IssuedCertificates, ThemingConstants.CrestAppsThemeId);
        var page = journey.Page.Page;
        await _site.Host.RunRecipeAsync(journey.Tenant.Name, new JsonObject
        {
            ["name"] = "Theme",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId }),
        });

        // Arrange: a site that moved, with its courses online.
        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await UploadAsync(page, "5.3", packages: 1);
        await journey.ClickAsync("Answer the questions");
        await page.GetByLabel("Publish courses at the end of the run").SelectOptionAsync("visible");
        await journey.AnswerAsync();
        var move = page.Url;
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();
        var (forum, response) = await ChangeAsync(journey);

        // Act 1: a visitor follows old addresses.
        await using (var visitor = await _site.OpenAsync(journey.Tenant.BaseAddress, Viewport.Named(viewportName)))
        {
            await visitor.GotoAsync($"course/view.php?id={Course}");
            await Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Forklift basics");
            await visitor.GotoAsync("course/view.php?id=999");
            await CheckAsync(visitor, "moodle-address-unknown");
            await visitor.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
            await visitor.Page.ReloadAsync(new() { WaitUntil = WaitUntilState.NetworkIdle });
            await CheckAsync(visitor, "moodle-address-unknown-dark");

            // Signing in leads back to the address.
            await Expect(visitor.Page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Link, new() { Name = "Sign in" })).ToHaveAttributeAsync("href", new Regex("course%2Fview.php%3Fid%3D999"));
        }

        await journey.Page.GotoAsync($"mod/forum/view.php?id={forum}");
        await Expect(page.GetByText("It opened something in the course")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-address-activity");
        await journey.ClickAsync("Open it in the Moodle archive");
        await Expect(page).ToHaveURLAsync(new Regex("moodle-archive"));

        // Act 2: an attempt whose questions are not in the quiz any more.
        await journey.Page.GotoAsync($"Admin/surveys/grading/{response}");
        await Expect(page.Locator("[data-survey-transcript]")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-transcript");

        // Act 3: the newer package, and what it did.
        await page.GotoAsync(move.Replace("/questions", string.Empty, StringComparison.Ordinal), new() { WaitUntil = WaitUntilState.NetworkIdle });
        await page.GetByText("Add a newer package").ClickAsync();
        await UploadAsync(page, "5.3-week", packages: 2);
        await journey.CheckAsync("moodle-later-package");
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();
        await journey.ClickAsync("Show report");
        await journey.CheckAsync("moodle-later-report");
        await page.Locator("a[href*='deleted_records']").First.ClickAsync();
        await Expect(page.GetByText("Maker's manual").First).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-later-deleted", _selects);
    }

    private static async Task UploadAsync(IPage page, string version, int packages)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "moodle-lab", "site-packages", version);

        await page.GetByLabel("Files of the package").SetInputFilesAsync(Directory.GetFiles(folder, "*.moodle.*"));
        await page.Locator("form[data-moodle-package-upload]:visible button[type=submit]").First.ClickAsync();
        await Expect(page.GetByText(packages == 1 ? "1 item / 1 item in total" : $"{packages} items / {packages} items in total").First).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await Expect(page.Locator("[data-moodle-run-state='Ready']").First).ToBeAttachedAsync(new() { Timeout = 60_000 });
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    // Somebody works on the course here, so the newer package finds it changed.
    private async Task<(string Forum, string Response)> ChangeAsync(MoodleJourney journey)
        => await _site.Host.InTenantAsync(journey.Tenant.Name, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var source = (await services.GetRequiredService<IMoodleSourceStore>().PageNewestAsync(0, 1, cancellationToken)).Items.Single();
            var ledger = services.GetRequiredService<IImportLedger>();
            var key = new ExternalRecordKey(source.GetSourceSystem(), MoodleTables.Courses, Course);
            var contents = services.GetRequiredService<IContentManager>();
            var course = await contents.GetAsync((await ledger.FindAsync([key], cancellationToken: cancellationToken))[key].Target.Id, VersionOptions.DraftRequired);

            course.Alter<CoursePart>(part => part.Summary = "Written here.");
            await contents.PublishAsync(course);

            var session = services.GetRequiredService<ISession>();
            var responses = await session.Query<SurveyResponse, SurveyResponseIndex>(collection: SurveysConstants.ResponsesCollectionName).ListAsync(cancellationToken);

            return ((await ledger.FindByAliasAsync(source.GetSourceSystem(), "forum:1", cancellationToken)).SourceId, responses.First(response => response.Transcript is { Count: > 0 }).ItemId);
        });
}
