using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// The owner of a site that was bought tries a move, and learns before it that their plan is too small.
/// </summary>
public sealed class MoodlePlanJourneyTests
{
    private readonly SiteFixture _site;

    public MoodlePlanJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheDryRun_TellsWhatThePlanHasNoRoomFor(string viewportName)
    {
        // Arrange
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName, SiteLimitsConstants.Feature);
        var page = journey.Page.Page;
        await _site.Host.ConfigureTenantAsync(
            journey.Tenant.Name,
            (TenantHierarchyConstants.SettingsKeys.Role, TenantHierarchyConstants.Roles.Child),
            ($"{TenantHierarchyConstants.SettingsKeys.Plan}:Limits:{LearningLimitKinds.PublishedCourses}", "0"),
            ($"{TenantHierarchyConstants.SettingsKeys.Plan}:Limits:{LearningLimitKinds.Learners}", "100"),
            ($"{TenantHierarchyConstants.SettingsKeys.Plan}:Limits:{SiteLimitKinds.Staff}", "3"));
        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1", "FIRE", "ALL");
        var movePage = page.Url;
        await journey.ClickAsync("Answer the questions");
        await journey.AnswerAsync();

        // Act 1
        await journey.ClickAsync("Start dry run");
        await journey.WaitForRunAsync();
        await page.GotoAsync(movePage);

        // Assert 1: nobody has to open the report to learn of it.
        await Expect(page.GetByText("The last dry run found more than the plan of this site allows.")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-plan-move");

        // Act 2
        await journey.ClickAsync("Show what has no room");

        // Assert 2
        var plan = page.GetByRole(AriaRole.Region, new() { Name = "Plan of this site" });
        await Expect(plan).ToContainTextAsync("after the run.");
        await Expect(plan).ToContainTextAsync("There is enough room.");
        await journey.CheckAsync("moodle-plan-report");
        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.ReloadAsync(new() { WaitUntil = WaitUntilState.NetworkIdle });
        await journey.CheckAsync("moodle-plan-report-dark");
        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await journey.ClickAsync("Show summary for the owner");
        await Expect(page.Locator(".moodle-summary")).ToContainTextAsync("What the plan of this site has no room for");
        await journey.CheckAsync("moodle-plan-summary");
    }
}
