using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// Staff resume a subscription from its page: the page offers it only when it can be resumed, and says what became of it.
/// </summary>
public sealed class SubscriptionResumeJourneyTests
{
    private readonly SiteFixture _site;

    public SubscriptionResumeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ATrialResumed_GoesBackToItsTrial(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName);
        var id = await JourneySubscriptions.CreateAsync(_site.Host, "Garden club", SubscriptionStatus.Paused, JourneySubscriptions.RunningTrial);
        await OpenAsync(page, id);

        // Act
        await ResumeAsync(page);

        // Assert
        await Expect(page.Page.GetByText("The subscription is in its trial again.")).ToBeVisibleAsync();
        await Expect(Status(page)).ToHaveTextAsync("Trial");
        await CheckAsync(page, "subscription-trial-resumed");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFinishedTerm_CantBeResumed(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName);
        var id = await JourneySubscriptions.CreateAsync(_site.Host, "Twelve week course", SubscriptionStatus.Expired, JourneySubscriptions.FinishedTerm);

        // Act
        await OpenAsync(page, id);

        // Assert
        await Expect(Status(page)).ToHaveTextAsync("Expired");
        await Expect(ResumeButton(page)).ToHaveCountAsync(0);
        await Expect(page.Page.GetByText("Nothing more can be done here: this subscription is canceled or has ended.")).ToBeVisibleAsync();
        await CheckAsync(page, "subscription-finished-term");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASubscriptionCanceledMeanwhile_IsNotSaidToBeActive(string viewportName)
    {
        // Arrange: the page is open while someone else cancels the subscription.
        await using var page = await OpenSiteAsync(viewportName);
        var id = await JourneySubscriptions.CreateAsync(_site.Host, "Tool library", SubscriptionStatus.Paused);
        await OpenAsync(page, id);
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ISubscriptionLifecycleService>()
            .CancelAsync(id, atPeriodEnd: false, "The customer called.", cancellationToken: TestContext.Current.CancellationToken));

        // Act
        await ResumeAsync(page);

        // Assert
        await Expect(page.Page.GetByText("The subscription was not resumed")).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("is active again")).ToHaveCountAsync(0);
        await Expect(Status(page)).ToHaveTextAsync("Canceled");
        await CheckAsync(page, "subscription-not-resumed");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator ResumeButton(SitePage page)
        => page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Resume", Exact = true });

    private static ILocator Status(SitePage page)
        => page.Page.Locator("dt:has-text('Status') + dd").First;

    private static async Task ResumeAsync(SitePage page)
    {
        await ResumeButton(page).ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Resume" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task OpenAsync(SitePage page, string id)
    {
        var response = await page.GotoAsync($"Admin/subscription-agreements/Detail/{id}");

        Assert.True(response?.Ok, $"The agreement's page answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private async Task<SitePage> OpenSiteAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its subscription in the hosted site.");
        }

        var page = await _site.OpenAsync(Viewport.Named(viewportName));
        await JourneySubscriptions.SetUpAsync(_site.Host);

        return page;
    }
}
