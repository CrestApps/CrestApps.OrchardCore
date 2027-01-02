using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// An operator limits what a site may hold and raises a limit for a while, and the people of the site see their plan and what they
/// use of it.
/// </summary>
public sealed class PlanAndUsageJourneyTests : IClassFixture<ParentSiteFixture>
{
    private readonly ParentSiteFixture _parent;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlanAndUsageJourneyTests"/> class.
    /// </summary>
    /// <param name="parent">The parent tenant.</param>
    public PlanAndUsageJourneyTests(ParentSiteFixture parent)
    {
        _parent = parent;
    }

    /// <summary>
    /// Gets the viewports to run at.
    /// </summary>
    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOperator_LimitsASite_AndRaisesALimitForAWhile(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var key = Guid.NewGuid().ToString("N")[..8];
        var site = await _parent.AddSiteAsync($"Harbor Training {key}", $"limits{key}");

        // Act 1: a site without a plan has no limits. A name that can't be used is refused and kept to be corrected.
        await page.GotoAsync("Admin/children");
        await new AdminListPage(page).Row(site.DisplayName).Locator("[data-bs-toggle='dropdown']:visible").First.ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Limits", Exact = true }).ClickAsync();
        await page.Page.WaitForURLAsync("**/limits");
        await CheckAsync(page, "child-limits-empty");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add another limit" }).ClickAsync();
        await page.Page.GetByLabel("Kind of limit").FillAsync("Staff accounts");
        await page.Page.GetByLabel("Limit", new() { Exact = true }).FillAsync("3");
        await SaveAsync(page);
        await Assertions.Expect(page.Page.Locator(".validation-summary-errors")).ToContainTextAsync("can't be the name of a limit");
        await CheckAsync(page, "child-limits-refused");
        await page.Page.GetByLabel("Kind of limit").FillAsync("Staff");
        await SaveAsync(page);

        // Assert 1: the site counts it now, and gives it its name.
        var staff = page.Page.Locator("[data-limit='Staff']");
        await Assertions.Expect(staff).ToContainTextAsync("Staff accounts");
        await Assertions.Expect(staff).ToContainTextAsync("used");
        await Assertions.Expect(page.Page.GetByLabel("Limit: Staff accounts")).ToHaveValueAsync("3");

        // Act 2
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Raise a limit" }).ClickAsync();
        await page.Page.Locator("#Limit").FillAsync("2");
        await page.Page.Locator("#EndsOn").FillAsync(DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await page.Page.Locator("#Reason").FillAsync("Spring campaign");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Raise the limit" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".validation-summary-errors")).ToContainTextAsync("Enter more than the 3 of the plan.");
        await CheckAsync(page, "child-limits-raise");
        await page.Page.Locator("#Limit").FillAsync("10");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Raise the limit" }).ClickAsync();

        // Assert 2
        await Assertions.Expect(page.Page.Locator("[data-raised='Staff']")).ToContainTextAsync("Spring campaign");
        await CheckAsync(page, "child-limits");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.Page.ReloadAsync();
        await CheckAsync(page, "child-limits-dark");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });

        // Act 3: the operator ends it early.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "End now" }).ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "End it" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-raised]")).ToHaveCountAsync(0);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheSite_SeesItsPlan_AndCanNotGoOverIt(string viewportName)
    {
        // Arrange: every staff account of the plan is used.
        var key = Guid.NewGuid().ToString("N")[..8];
        var site = await _parent.AddSiteAsync($"Harbor Training {key}", $"usage{key}");
        await _parent.Host.InTenantAsync(site.TenantName, services => OrchardTestHost.CreateUserAsync(services, "runner", OrchardCoreConstants.Roles.Administrator));
        await _parent.Host.InTenantAsync(site.TenantName, services => OrchardTestHost.CreateUserAsync(services, "member"));
        await _parent.LimitAsync(site.EntryId, "Starter", new() { [SiteLimitKinds.Staff] = 1, ["Storage"] = 5 });
        await using var page = await _parent.OpenChildAsync($"http://{site.Host}/Login", viewportName);
        await page.SignInAsync("runner", TestSiteLogin.Password);

        // Act and assert 1
        await page.GotoAsync("Admin/plan-and-usage");
        await Assertions.Expect(page.Page.GetByText("This site runs on the plan 'Starter'.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("[data-usage='Staff']")).ToContainTextAsync("Limit reached");
        await Assertions.Expect(page.Page.Locator("[data-usage='Storage']")).ToContainTextAsync("Nothing on this site counts it.");
        await CheckAsync(page, "plan-and-usage");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.Page.ReloadAsync();
        await CheckAsync(page, "plan-and-usage-dark");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });

        // Act and assert 2: another account can't become staff.
        await page.GotoAsync("Admin/Users/Index");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "member" }).First.ClickAsync();
        await page.Page.Locator("label").Filter(new() { HasText = "Administrator" }).First.ClickAsync();
        await SaveAsync(page);
        await Assertions.Expect(page.Page.Locator(".validation-summary-errors")).ToContainTextAsync("The plan of this site has");
        await page.ScreenshotAsync("plan-and-usage-staff-refused");
        Assert.Empty(page.Problems);
    }

    private static Task SaveAsync(SitePage page)
        => page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
