using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.PlaywrightTests.ProfessionalServicesAnalytics;

/// <summary>
/// The insights page as two people: a viewer, who reads the cards and finds no button on them, and a manager, who marks a
/// card handled, opens it again and dismisses it. Their professional services KPIs report shows the trend of the whole site to the manager
/// only. In both list layouts, on a tenant of its own.
/// </summary>
public sealed class ProfessionalServicesInsightsJourneyTests
{
    private const string Viewer = "insights-viewer";
    private const string Manager = "insights-manager";

    private static readonly string[] _layouts = ["List", "Grid"];

    // The list's filters are Orchard Core's select picker, as on its own Content items list: its style sheet takes the
    // focus outline of the buttons away and the admin theme's takes the shadow that replaces it.
    private static readonly string[] _filterFocus =
    [
        "focus-visible: button \"Open\":",
        "focus-visible: button \"Any kind\":",
        "focus-visible: button \"Handled\":",
        "focus-visible: button \"Dismissed\":",
    ];

    private readonly SiteFixture _site;

    public ProfessionalServicesInsightsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Viewer_ReadsTheCards_AndAManagerChangesThem(string viewportName)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey keeps insight cards on a tenant of the hosted site.");
        }

        // Arrange
        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, ProfessionalServicesAnalyticsConstants.Feature);
        await UserAsync(tenant, Viewer, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics);
        await UserAsync(tenant, Manager, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials, ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights);
        await SeedAsync(tenant);

        // One person at a time, each in the only open tab.
        await using (var viewer = await SignInAsync(tenant, viewport, Viewer))
        {
            foreach (var layout in _layouts)
            {
                // Act
                await viewer.GotoAsync("Admin/professional-services/insights");
                await ChooseLayoutAsync(viewer, layout);

                // Assert: both cards, the second without its loss, and nothing to change them with.
                await Expect(Card(viewer, "card-contoso")).ToContainTextAsync("Contoso");
                await Expect(Card(viewer, "card-fabrikam")).ToContainTextAsync("Fabrikam");
                await Expect(Card(viewer, "card-fabrikam")).Not.ToContainTextAsync("250");
                await Expect(viewer.Page.GetByRole(AriaRole.Button, new() { Name = "Mark handled" })).ToHaveCountAsync(0);
                await Expect(viewer.Page.GetByRole(AriaRole.Button, new() { Name = "Dismiss", Exact = true })).ToHaveCountAsync(0);
                await Expect(viewer.Page.GetByText("Dismiss a card that needs nothing")).ToHaveCountAsync(0);
                await CheckAsync(viewer, $"professional-services-insights-viewer-{layout}");
            }

            // Assert: the trend counts the whole site, so the viewer's report has none.
            await viewer.GotoAsync("Admin/Reports/view/professional-services-kpis");
            await Expect(viewer.Page.GetByText("Service levels").First).ToBeVisibleAsync();
            await Expect(viewer.Page.GetByText("The whole site, from the KPIs kept every night.")).ToHaveCountAsync(0);
            await CheckAsync(viewer, "professional-services-kpis-viewer");
        }

        await using (var manager = await SignInAsync(tenant, viewport, Manager))
        {
            foreach (var layout in _layouts)
            {
                // Act
                await manager.GotoAsync("Admin/professional-services/insights");
                await ChooseLayoutAsync(manager, layout);

                // Assert: the manager sees the loss too.
                await Expect(Card(manager, "card-fabrikam")).ToContainTextAsync("250");
                await Expect(manager.Page.GetByRole(AriaRole.Button, new() { Name = "Mark handled" })).ToHaveCountAsync(2);
                await Expect(manager.Page.GetByText("Dismiss a card that needs nothing")).ToBeVisibleAsync();
                await CheckAsync(manager, $"professional-services-insights-manager-{layout}");
            }

            // Act: the manager marks one handled by keyboard, and dismisses the other.
            await manager.GotoAsync("Admin/professional-services/insights");
            await ChooseLayoutAsync(manager, "List");
            var handle = Card(manager, "card-contoso").GetByRole(AriaRole.Button, new() { Name = "Mark handled" });
            await handle.FocusAsync();
            await manager.Page.Keyboard.PressAsync("Enter");
            await Expect(Card(manager, "card-contoso")).ToHaveCountAsync(0);
            await Card(manager, "card-fabrikam").GetByRole(AriaRole.Button, new() { Name = "Dismiss", Exact = true }).ClickAsync();
            await Expect(Card(manager, "card-fabrikam")).ToHaveCountAsync(0);
            await CheckAsync(manager, "professional-services-insights-manager-empty");

            // Assert: the manager's report has the trend.
            await manager.GotoAsync("Admin/Reports/view/professional-services-kpis");
            await Expect(manager.Page.GetByText("The whole site, from the KPIs kept every night.")).ToBeVisibleAsync();
            await CheckAsync(manager, "professional-services-kpis-manager");
        }

        await using (var viewer = await SignInAsync(tenant, viewport, Viewer))
        {
            // Assert: it is so for the viewer too, who finds the handled card without a button.
            await viewer.GotoAsync("Admin/professional-services/insights");
            await Expect(viewer.Page.Locator("[data-insight-id]")).ToHaveCountAsync(0);
            await viewer.GotoAsync("Admin/professional-services/insights?status=Handled");
            await Expect(Card(viewer, "card-contoso")).ToBeVisibleAsync();
            await Expect(viewer.Page.GetByRole(AriaRole.Button, new() { Name = "Open again" })).ToHaveCountAsync(0);
            await CheckAsync(viewer, "professional-services-insights-viewer-handled");
        }

        await using (var manager = await SignInAsync(tenant, viewport, Manager))
        {
            // Act and assert: the manager opens it again.
            await manager.GotoAsync("Admin/professional-services/insights?status=Handled");
            await Card(manager, "card-contoso").GetByRole(AriaRole.Button, new() { Name = "Open again" }).ClickAsync();
            await manager.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await manager.GotoAsync("Admin/professional-services/insights");
            await Expect(Card(manager, "card-contoso")).ToBeVisibleAsync();
        }
    }

    private async Task<SitePage> SignInAsync(TestTenant tenant, Viewport viewport, string userName)
    {
        var page = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await page.SignInAsync(userName, TestSiteLogin.Password);

        return page;
    }

    private static ILocator Card(SitePage page, string id)
        => page.Page.Locator($"[data-insight-id='{id}']");

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _filterFocus);

        // The same page in dark mode, to look at, without the fade between the two color schemes.
        await page.Page.AddStyleTagAsync(new() { Content = "*, *::before, *::after { transition: none !important; }" });
        await page.Page.EvaluateAsync("document.documentElement.setAttribute('data-bs-theme', 'dark')");
        await page.ScreenshotAsync($"{name}-dark");
        await page.Page.EvaluateAsync("document.documentElement.setAttribute('data-bs-theme', 'light')");
    }

    // Two cards, one with a reason about money, and two nights of snapshots.
    private Task SeedAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var today = await services.GetRequiredService<ProfessionalServicesKpiService>().GetTodayAsync();

            foreach (var (id, name, reasons) in new (string, string, ProfessionalServicesInsightReason[])[]
            {
                ("card-contoso", "Contoso", [Ending(today, 40)]),
                ("card-fabrikam", "Fabrikam", [Ending(today, 9), new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.NegativeMargin, Severity = ProfessionalServicesInsightSeverity.High, Financial = true, Amount = -250m, Currency = "USD", Days = 90 }]),
            })
            {
                await session.SaveAsync(new ProfessionalServicesInsight
                {
                    ItemId = id,
                    Kind = ProfessionalServicesInsightKind.AtRiskAgreement,
                    SubjectKind = ProfessionalServicesInsightSubjects.Account,
                    SubjectId = name,
                    SubjectName = name,
                    Severity = reasons.Max(reason => reason.Severity),
                    Fingerprint = id,
                    Reasons = [.. reasons],
                    AsOf = today.AddDays(-1),
                    DetectedUtc = DateTime.UtcNow.AddDays(-1),
                    LastSeenUtc = DateTime.UtcNow.AddHours(-6),
                }, collection: ProfessionalServicesAnalyticsConstants.CollectionName);
            }

            var snapshots = services.GetRequiredService<ProfessionalServicesKpiSnapshotService>();
            await snapshots.TakeAsync(today.AddDays(-2), TestContext.Current.CancellationToken);
            await snapshots.TakeAsync(today.AddDays(-1), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync();
        });

    private static ProfessionalServicesInsightReason Ending(DateOnly today, int days)
        => new() { Code = ProfessionalServicesInsightReasons.EndingWithoutRenewal, Severity = ProfessionalServicesInsightSeverity.Medium, Date = today.AddDays(days), Days = days };

    private async Task UserAsync(TestTenant tenant, string userName, params Permission[] permissions)
    {
        // The role is stored in its own scope first, so the user's scope finds it.
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            string[] names = ["AccessAdminPanel", "ViewReports", .. permissions.Select(permission => permission.Name)];
            var created = await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(new Role { RoleName = userName, RoleClaims = [.. names.Select(name => RoleClaim.Create(name))] });

            Assert.True(created.Succeeded);
        });
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));
            Assert.True((await users.AddToRoleAsync(await users.FindByNameAsync(userName), userName)).Succeeded);
        });
    }

    // The list's own switch, which keeps the choice for the person.
    private static async Task ChooseLayoutAsync(SitePage page, string layout)
    {
        var choice = page.Page.Locator(".admin-list-layout-selector").GetByRole(AriaRole.Link, new() { Name = layout, Exact = true });

        await choice.ClickAsync();
        await Expect(choice).ToHaveAttributeAsync("aria-current", "true");
    }
}
