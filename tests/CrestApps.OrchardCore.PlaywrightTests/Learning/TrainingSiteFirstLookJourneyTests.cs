using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// The first look at a site set up from the Training business recipe: what a visitor, a learner and the owner find before
/// anyone changed anything, and the home page once a course is published, in light and dark.
/// </summary>
public sealed class TrainingSiteFirstLookJourneyTests
{
    private const string Learner = "lee";

    private const string CourseTitle = "First aid at work";

    // Orchard Core's login and registration forms order their fields with tabindex, and the registration form has no h1.
    private static readonly string[] _accountForm = ["tabindex: input#", "tabindex: button.btn.btn-primary", "one-h1: page: 0 visible h1 headings"];

    private readonly SiteFixture _site;

    public TrainingSiteFirstLookJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ANewTrainingSite_IsReadyForItsVisitorsLearnersAndOwner(string viewportName)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a site of its own in the hosted site.");
        }

        // Arrange
        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, Learner));

        // Act and assert 1: a visitor of the empty site.
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await visitor.GotoAsync("");
        await Assertions.Expect(visitor.Page.GetByText("No courses are published yet. Please come back soon.")).ToBeVisibleAsync();
        await CheckAsync(visitor, "training-home-empty");
        await visitor.GotoAsync("learning/catalog");
        await CheckAsync(visitor, "training-catalog-empty");
        await visitor.GotoAsync("Login");
        await CheckAsync(visitor, "training-login", _accountForm);
        await visitor.GotoAsync("Register");
        await CheckAsync(visitor, "training-register", _accountForm);

        // Act and assert 2: the first course is published; the home page shows it in both color modes.
        await _site.Host.InTenantAsync(tenant.Name, PublishCourseAsync);
        await visitor.GotoAsync("");
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = CourseTitle, Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(MenuLink(visitor, "Courses")).ToHaveCountAsync(1);
        await Assertions.Expect(MenuLink(visitor, "My learning")).ToHaveCountAsync(0);
        await CheckAsync(visitor, "training-home-light");

        await SetColorModeAsync(visitor, "Dark");
        await visitor.GotoAsync("");
        await CheckAsync(visitor, "training-home-dark");
        await visitor.GotoAsync("learning/catalog");
        await CheckAsync(visitor, "training-catalog-dark");

        // Act and assert 3: a learner finds their own page in the menu.
        await using var learner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await learner.SignInAsync(Learner, TestSiteLogin.Password);
        await learner.GotoAsync("");
        await Assertions.Expect(MenuLink(learner, "My learning")).ToHaveCountAsync(1);
        await learner.GotoAsync("learning");
        await CheckAsync(learner, "training-my-learning");

        // Act and assert 4: the owner opens the setup guide.
        await using var owner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await owner.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await owner.GotoAsync("Admin/commerce/setup");
        await CheckAsync(owner, "training-setup-guide");
    }

    private static ILocator MenuLink(SitePage page, string name)
        => page.Page.Locator("nav.navbar a.nav-link, header a.nav-link").Filter(new() { HasText = name });

    private static async Task SetColorModeAsync(SitePage page, string mode)
    {
        if (page.Viewport.IsMobile)
        {
            await page.Page.Locator(".navbar-toggler").ClickAsync();
            await Assertions.Expect(page.Page.Locator("#navbar.show")).ToBeVisibleAsync();
        }

        await page.Page.Locator("#bd-theme").ClickAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = mode }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", mode.ToLowerInvariant());
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private static async Task PublishCourseAsync(IServiceProvider services)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var course = await contentManager.NewAsync(LearningConstants.ContentTypes.Course);

        course.DisplayText = CourseTitle;
        course.Alter<TitlePart>(part => part.Title = CourseTitle);

        await contentManager.CreateAsync(course, VersionOptions.Published);
    }
}
