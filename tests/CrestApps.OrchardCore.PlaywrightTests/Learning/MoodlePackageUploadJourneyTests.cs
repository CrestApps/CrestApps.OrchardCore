using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using CrestApps.OrchardCore.Users;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager uploads the package of a whole Moodle site over a connection that breaks, in two sittings, and
/// starts a dry run with it.
/// </summary>
public sealed class MoodlePackageUploadJourneyTests
{
    private readonly SiteFixture _site;

    public MoodlePackageUploadJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APackage_IsUploaded_AlsoWhenTheConnectionBreaks(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName, UsersConstants.Feature.LegacyPasswords);
        var page = journey.Page.Page;
        var folder = Path.Combine(AppContext.BaseDirectory, "moodle-lab", "site-packages", "5.3");
        var manifest = CopyWithPasswords(Directory.GetFiles(folder, "*.moodle.json").Single());
        var volume = Directory.GetFiles(folder, "*.moodle.vol").Single();
        var ranges = new List<string>();

        // The package of the lab is small, so the page is told to send it in small parts.
        await page.RouteAsync(
            url => url.Contains("/Admin/learning/moodle/", StringComparison.OrdinalIgnoreCase) && !url.Contains("/packages/", StringComparison.OrdinalIgnoreCase),
            async route =>
            {
                if (route.Request.Method != "GET" || route.Request.ResourceType != "document")
                {
                    await route.ContinueAsync();

                    return;
                }

                var response = await route.FetchAsync(new() { MaxRedirects = 0 });
                await route.FulfillAsync(new() { Response = response, Body = (await response.TextAsync()).Replace("maxChunkSize&quot;:26214400", "maxChunkSize&quot;:50000", StringComparison.Ordinal) });
            });

        // The second part never arrives the first time.
        await page.RouteAsync("**/packages/*/upload", async route =>
        {
            ranges.Add(route.Request.Headers["content-range"].Split('/')[0]);

            if (ranges.Count == 2)
            {
                await route.AbortAsync("connectionreset");
            }
            else
            {
                await route.ContinueAsync();
            }
        });

        // Act 1: a new move, and the manifest alone.
        await journey.Page.GotoAsync("Admin/learning/moodle");
        await journey.ClickAsync("New move");
        await page.GetByLabel("Files of the package").SetInputFilesAsync(volume);
        await UploadAsync();
        await Expect(page.Locator("[data-moodle-upload-error]")).ToContainTextAsync("Choose the manifest as well");
        await journey.CheckAsync("moodle-package-create");
        await page.GetByLabel("Files of the package").SetInputFilesAsync(manifest);
        await UploadAsync();
        await Expect(page.Locator("[data-moodle-upload-error]")).ToContainTextAsync("1 of 1 are missing");
        await journey.ClickAsync("Continue");
        await Expect(page.GetByText("1 file is still missing")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-package-missing");

        // Act 2: the rest, over a connection that breaks.
        await page.GetByLabel("Files that are still missing").SetInputFilesAsync(volume);
        await UploadAsync();
        await Expect(page.Locator("[data-moodle-run-state='Ready']")).ToBeAttachedAsync(new() { Timeout = 60_000 });

        // The browser tells of the connection that was cut on purpose.
        journey.Page.ClearProblems();
        Assert.Equal(["bytes 0-49999", "bytes 50000-99999", "bytes 50000-99999"], ranges.Take(3));
        await Expect(page.GetByText("What the package has")).ToBeVisibleAsync();
        await page.GetByText("What stays in Moodle").ClickAsync();
        await page.GetByText("Add a newer package").ClickAsync();
        await journey.CheckAsync("moodle-package-ready");

        // Act 3: the passwords of a Moodle with a pepper can be checked only with it.
        await page.GetByText("Moodle adds a pepper to its passwords").ClickAsync();
        await page.GetByLabel("Pepper", new() { Exact = true }).FillAsync("LAB-pepper#1");
        await journey.ClickAsync("Add pepper");
        await Expect(page.GetByText("1 pepper is saved.")).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-package-pepper");

        // Act 4: a dry run reads it.
        await journey.ClickAsync("Start dry run");
        await journey.WaitForRunAsync();
        await Expect(page.Locator("[data-moodle-run-state]")).ToContainTextAsync("Nothing was written");
        await journey.Page.GotoAsync("Admin/learning/moodle");
        await journey.CheckAsync("moodle-package-moves");

        Task UploadAsync() => page.Locator("form[data-moodle-package-upload] button[type=submit]").First.ClickAsync();
    }

    // The package of the lab was made without passwords. What the page shows of them is told by the manifest.
    private static string CopyWithPasswords(string manifest)
    {
        var content = JsonNode.Parse(File.ReadAllText(manifest)).AsObject();
        var path = Path.Combine(Directory.CreateTempSubdirectory("moodle-package").FullName, Path.GetFileName(manifest));

        content["hasPasswords"] = true;
        File.WriteAllText(path, content.ToJsonString());

        return path;
    }
}
