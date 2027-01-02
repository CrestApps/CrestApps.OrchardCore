using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A person at the pages of a move from Moodle, on a site of its own.
/// </summary>
internal sealed class MoodleJourney : IAsyncDisposable
{
    private const float RunTimeout = 90_000;

    private MoodleJourney(SitePage page, TestTenant tenant)
    {
        Page = page;
        Tenant = tenant;
    }

    public SitePage Page { get; }

    public TestTenant Tenant { get; }

    public static async Task<MoodleJourney> StartAsync(SiteFixture site, string viewportName, params string[] features)
    {
        if (site.SkipReason is not null || site.Host is null)
        {
            Assert.Skip(site.SkipReason ?? "The journey sets up a site of its own in the hosted site.");
        }

        var tenant = await site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [
                MoodleConstants.MoveFeature,
                LearningConstants.Features.CourseCategories,
                LearningConstants.Features.Cohorts,
                "CrestApps.OrchardCore.Learning.Assessments.Gradebook",
                CourseworkConstants.Feature,
                UsersConstants.Feature.Cohorts,
                .. features,
            ]);
        var page = await site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return new MoodleJourney(page, tenant);
    }

    public ValueTask DisposeAsync()
        => Page.DisposeAsync();

    /// <summary>
    /// Uploads backups of the lab on the page that is open, and waits for the page of the move.
    /// </summary>
    public async Task UploadAsync(params string[] courses)
    {
        await Page.Page.GetByLabel("Course backups").SetInputFilesAsync(courses.Select(course => Path.Combine(AppContext.BaseDirectory, "moodle-lab", "5.3", course + ".mbz")));
        await Page.Page.Locator("form[data-moodle-upload] button[type=submit]").ClickAsync();
        await Expect(Page.Page.GetByRole(AriaRole.Heading, new() { Name = "1. Course backups" })).ToBeVisibleAsync(new() { Timeout = RunTimeout });
        await Page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Gives every question of the page that has no answer the first one there is, and saves.
    /// </summary>
    public async Task AnswerAsync()
    {
        foreach (var question in await Page.Page.Locator("[data-moodle-question] select").AllAsync())
        {
            if (await question.InputValueAsync() is "")
            {
                await question.SelectOptionAsync(new SelectOptionValue { Index = 1 });
            }
        }

        await ClickAsync("Save");
    }

    /// <summary>
    /// Presses a button or a link of the page, and waits for the next page.
    /// </summary>
    public async Task ClickAsync(string name)
    {
        await Page.Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true })
            .Or(Page.Page.GetByRole(AriaRole.Link, new() { Name = name, Exact = true }))
            .First.ClickAsync();
        await Page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Presses a link that downloads a file, and gives the path of the file.
    /// </summary>
    public async Task<string> DownloadAsync(string name)
    {
        var link = await FindActionAsync(name);
        Page.ExpectDownload(await link.EvaluateAsync<string>("link => link.href"));
        var download = await Page.Page.RunAndWaitForDownloadAsync(() => link.ClickAsync());

        return await download.PathAsync();
    }

    /// <summary>
    /// Confirms the question the page asks.
    /// </summary>
    public async Task ConfirmAsync()
    {
        await Page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await Page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Waits until the run on the page has ended. The page reads by itself how far it is.
    /// </summary>
    public async Task WaitForRunAsync()
    {
        await Expect(Page.Page.Locator("[data-moodle-run-state='Completed']")).ToBeVisibleAsync(new() { Timeout = RunTimeout });
        await Page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Takes the picture of a page, and checks it for errors, accessibility and UX.
    /// </summary>
    public async Task CheckAsync(string name, params string[] upstreamFindings)
    {
        await Page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, Page, await Page.CheckAccessibilityAsync(), await Page.CheckUxAsync(), upstreamFindings);
    }

    /// <summary>
    /// Presses a button that opens something on the page.
    /// </summary>
    public async Task OpenMenuAsync(string name)
        => await (await FindActionAsync(name)).ClickAsync();

    private async Task<ILocator> FindActionAsync(string name)
    {
        var action = Page.Page.Locator("a, button").Filter(new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(name) + "\\s*$") }).Locator("visible=true").First;

        // The bottom bar keeps the less used buttons in a menu where there is no room for them.
        if (!await action.IsVisibleAsync())
        {
            await Page.Page.GetByRole(AriaRole.Button, new() { Name = "More actions" }).ClickAsync();
        }

        return action;
    }
}
