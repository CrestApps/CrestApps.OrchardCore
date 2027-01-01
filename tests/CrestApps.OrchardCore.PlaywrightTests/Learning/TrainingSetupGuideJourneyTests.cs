using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// From a new training site to the first sale with only the setup guide: the owner sets the brand, imports a package, prices
/// the course, adds its certificate and tries it; a learner buys it with the Test payments provider, completes it, and gets
/// a certificate that anyone can verify.
/// </summary>
public sealed partial class TrainingSetupGuideJourneyTests
{
    private const string Learner = "lee";

    private const string CourseTitle = "Working at heights";

    // The package runs in a frame of its own document; its title and language are the author's.
    private static readonly string[] _player = [];

    private readonly SiteFixture _site;

    public TrainingSetupGuideJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheGuideAlone_TakesAnOwnerToAFirstSaleAndACertificate(string viewportName)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a site of its own in the hosted site.");
        }

        // Arrange
        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness, CheckoutConstants.Features.TestProvider);
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, Learner));

        // Act 1: the owner goes through the guide.
        await using var owner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await owner.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await OpenStepAsync(owner, "brand");
        await CheckAsync(owner, "guide-brand");
        await Field(owner, "brand", "scheme").SelectOptionAsync(new SelectOptionValue { Label = "Ocean" });
        await RunAsync(owner, "brand", "Your brand is saved.");

        await OpenStepAsync(owner, "first-course");
        await CheckAsync(owner, "guide-first-course");
        await Field(owner, "first-course", "file").SetInputFilesAsync(new FilePayload { Name = "heights.zip", MimeType = "application/zip", Buffer = Package() });
        await RunAsync(owner, "first-course", $"'{CourseTitle}' is published and ready to take.");

        await OpenStepAsync(owner, "course-price");
        await CheckAsync(owner, "guide-course-price");
        await Field(owner, "course-price", "price").FillAsync("49.50");
        await RunAsync(owner, "course-price", $"'{CourseTitle}' is on sale.");

        await OpenStepAsync(owner, "course-certificate");
        await CheckAsync(owner, "guide-course-certificate");
        await RunAsync(owner, "course-certificate", $"People who complete '{CourseTitle}' get the certificate '{CourseTitle}'.");

        // An optional step that is skipped doesn't hold up the rest.
        await OpenStepAsync(owner, "team-seats");
        await CheckAsync(owner, "guide-team-seats");
        await Step(owner, "team-seats").GetByRole(AriaRole.Button, new() { Name = "Skip this step" }).ClickAsync();
        await owner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Step(owner, "team-seats")).ToContainTextAsync("Skipped:");

        await OpenStepAsync(owner, "test-enrollment");
        await RunAsync(owner, "test-enrollment", $"You are enrolled in '{CourseTitle}'.");
        await OpenStepAsync(owner, "test-enrollment");
        await CheckAsync(owner, "guide-done");

        // Act 2: a learner finds the course on the home page and buys it.
        await using var learner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await learner.SignInAsync(Learner, TestSiteLogin.Password);
        await learner.GotoAsync("");
        await learner.Page.GetByRole(AriaRole.Link, new() { Name = CourseTitle, Exact = true }).ClickAsync();
        await learner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(learner.Page.Locator("main")).ToContainTextAsync("$49.50");
        await CheckAsync(learner, "course-for-sale");
        await BuyAsync(learner);
        await CheckAsync(learner, "course-bought");

        // Act 3: they take it, and its package reports it complete.
        await learner.GotoAsync("learning");
        await Expect(learner.Page.Locator("main")).ToContainTextAsync(CourseTitle);
        await CheckAsync(learner, "my-learning-bought");
        await learner.Page.Locator("main").GetByRole(AriaRole.Link, new() { NameRegex = StartPattern() }).First.ClickAsync();
        await learner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(learner, "course-player", _player);
        await Expect(learner.Page.Locator("[data-learning-completed]")).ToBeHiddenAsync();
        await learner.Page.Locator("[data-package-launch]").ClickAsync();
        await Expect(learner.Page.FrameLocator("iframe").GetByText("Reported as complete")).ToBeVisibleAsync();
        await Expect(learner.Page.GetByText("You completed the course.").First).ToBeVisibleAsync();

        // Assert: the certificate is there, and a stranger can verify it.
        await learner.GotoAsync("learning/certifications");
        await Expect(learner.Page.Locator("main")).ToContainTextAsync(CourseTitle);
        await CheckAsync(learner, "my-certifications");
        var verify = await learner.Page.Locator("a[href*='/certificates/verify/']:not([href$='.pdf'])").First.GetAttributeAsync("href");

        await using var stranger = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await stranger.GotoAsync(new Uri(tenant.BaseAddress, verify).ToString());
        await Expect(stranger.Page.Locator("main")).ToContainTextAsync(CourseTitle);
        await Expect(stranger.Page.Locator("main")).ToContainTextAsync("valid", new() { IgnoreCase = true });
        await CheckAsync(stranger, "certificate-verified");

        // The sale finished the guide's own last step too.
        await OpenStepAsync(owner, "test-order");
        await Expect(Step(owner, "test-order")).ToContainTextAsync("was paid");
    }

    private static async Task BuyAsync(SitePage page)
    {
        var browser = page.Page;

        await browser.RunAndWaitForRequestFinishedAsync(
            () => browser.GetByRole(AriaRole.Button, new() { Name = "Add to cart" }).First.ClickAsync(),
            new() { Predicate = request => request.Url.Contains("/cart/mini", StringComparison.Ordinal) });
        await page.GotoAsync("cart");
        await browser.Locator("main").GetByRole(AriaRole.Button, new() { Name = "Checkout" }).ClickAsync();
        await browser.WaitForURLAsync(url => url.Contains("/Checkout/", StringComparison.OrdinalIgnoreCase));
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.Locator("[name='Contact.Name']").FillAsync("Lee Learner");
        await browser.Locator("#checkout-submit").ClickAsync();
        await browser.WaitForURLAsync("**/Payment");
        await browser.Locator("label[for='payment-method-test']").ClickAsync();
        await browser.Locator("#checkout-submit").ClickAsync();
        await browser.WaitForURLAsync("**/Checkout/Confirmation/**");
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task OpenStepAsync(SitePage page, string step)
    {
        await page.GotoAsync("Admin/commerce/setup?step=" + step);
        await Expect(page.Page.Locator($"#setup-{step}-body")).ToBeVisibleAsync();
    }

    private static async Task RunAsync(SitePage page, string step, string message)
    {
        await Step(page, step).Locator("form button.btn-primary").ClickAsync();
        await Expect(page.Page.GetByText(message).First).ToBeVisibleAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Step(page, step)).ToContainTextAsync("Done:");
    }

    private static ILocator Step(SitePage page, string step)
        => page.Page.Locator("#setup-" + step);

    private static ILocator Field(SitePage page, string step, string field)
        => page.Page.Locator($"#setup-{step}-{field}");

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private static byte[] Package()
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "imsmanifest.xml", $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <manifest identifier="first.sale" version="1" xmlns="http://www.imsproject.org/xsd/imscp_rootv1p1p2" xmlns:adlcp="http://www.adlnet.org/xsd/adlcp_rootv1p2">
                  <metadata><schema>ADL SCORM</schema><schemaversion>1.2</schemaversion></metadata>
                  <organizations default="O"><organization identifier="O"><title>{CourseTitle}</title><item identifier="I1" identifierref="R1"><title>{CourseTitle}</title></item></organization></organizations>
                  <resources><resource identifier="R1" type="webcontent" adlcp:scormtype="sco" href="index.html"><file href="index.html"/></resource></resources>
                </manifest>
                """);
            Add(archive, "index.html", """
                <!DOCTYPE html>
                <html lang="en">
                <head><meta name="viewport" content="width=device-width, initial-scale=1"><title>Working at heights</title></head>
                <body style="font-family: sans-serif">
                  <h1>Working at heights</h1>
                  <p id="state">Loading</p>
                  <script>
                    window.addEventListener('load', function () {
                      var scope = window;
                      while (!scope.API && scope.parent && scope.parent !== scope) { scope = scope.parent; }
                      var api = scope.API;
                      api.LMSInitialize('');
                      api.LMSSetValue('cmi.core.lesson_status', 'completed');
                      api.LMSCommit('');
                      api.LMSFinish('');
                      document.getElementById('state').textContent = 'Reported as complete';
                    });
                  </script>
                </body>
                </html>
                """);
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    [GeneratedRegex("^(Start|Continue|Open)")]
    private static partial Regex StartPattern();
}
