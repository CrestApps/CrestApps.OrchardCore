using System.Net;
using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell.Models;
using Cookie = System.Net.Cookie;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// The address of a sold site that was not paid: what a visitor reads, and how its buyer pays and gets back to it.
/// </summary>
public sealed class SuspendedSiteJourneyTests : IClassFixture<SellerStoreFixture>
{
    private readonly SellerStoreFixture _seller;

    public SuspendedSiteJourneyTests(SellerStoreFixture seller)
    {
        _seller = seller;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ABuyer_GoesFromThePageToPaid_AndBackToTheirSite(string viewportName)
    {
        // Arrange: a site whose renewal was not paid in time.
        await using var buyer = await _seller.OpenAsync(viewportName, isCustomer: true);
        var job = await SellAsync(buyer);

        await ChangeAsync(job, service => service.MarkPastDueAsync(job.SubscriptionId, "The card was declined.", TestContext.Current.CancellationToken));
        await ChangeAsync(job, service => service.ExpireAsync(job.SubscriptionId, "Not paid.", TestContext.Current.CancellationToken));

        // Act 1: a visitor.
        await using var visitor = await _seller.OpenSiteAsync(job.SiteUrl, viewportName);
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "This site is not available right now" })).ToBeVisibleAsync();
        await CheckHostPageAsync(visitor, "suspended-site-visitor");

        // Act 2: the buyer sees it in their sites, and follows the link of the page.
        await buyer.GotoAsync("Admin/my-sites");
        await Assertions.Expect(buyer.Page.Locator("[data-filter-value]").Filter(new() { HasText = "Suspended" })).ToBeVisibleAsync();
        await CheckAsync(buyer, "suspended-site-my-sites");
        var link = new Uri(await visitor.Page.GetByRole(AriaRole.Link, new() { Name = "Sign in to see what you can do" }).GetAttributeAsync("href"));
        await buyer.GotoAsync(link.AbsolutePath.TrimStart('/'));
        await Assertions.Expect(buyer.Page.GetByText("This subscription stopped because the payment was missing.")).ToBeVisibleAsync();
        await Assertions.Expect(buyer.Page.GetByText("It is suspended at the moment.")).ToBeVisibleAsync();
        await CheckAsync(buyer, "suspended-site-pay");
        await buyer.Page.GetByRole(AriaRole.Button, new() { Name = "Enter a card and pay" }).ClickAsync();
        await Assertions.Expect(buyer.Page.GetByText("Your payment was received")).ToBeVisibleAsync();
        await CheckAsync(buyer, "suspended-site-paid");

        // Assert: the site runs again.
        await Assertions.Expect(buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Open your site" })).ToHaveAttributeAsync("href", job.SiteUrl);
        await visitor.GotoAsync("Login");
        await Assertions.Expect(visitor.Page.Locator("input[type='password']")).ToBeVisibleAsync();
        await buyer.GotoAsync(link.AbsolutePath.TrimStart('/'));
        await Assertions.Expect(buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Open the site" })).ToBeVisibleAsync();
        await CheckAsync(buyer, "suspended-site-owner-running");
        Assert.Empty(buyer.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task StaffSuspendASiteForMaintenance_AndOtherPeopleLearnNothing(string viewportName)
    {
        // Arrange
        await using var buyer = await _seller.OpenAsync(viewportName, isCustomer: true);
        var job = await SellAsync(buyer);
        var entryId = (await _seller.Store.FindChildAsync(job)).Entry.EntryId;
        await using var staff = await _seller.OpenAsync(viewportName, isCustomer: false);

        // Act 1: staff suspend it for maintenance.
        await staff.GotoAsync($"Admin/children/{entryId}/suspend");
        await staff.Page.GetByLabel("It is down for maintenance").CheckAsync();
        await CheckAsync(staff, "suspended-site-maintenance-form");
        await staff.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await Assertions.Expect(staff.Page.GetByText("was suspended.")).ToBeVisibleAsync();

        // Assert 1
        await using var visitor = await _seller.OpenSiteAsync(job.SiteUrl, viewportName);
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "This site is down for maintenance" })).ToBeVisibleAsync();
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Link)).ToHaveCountAsync(0);
        await CheckHostPageAsync(visitor, "suspended-site-maintenance");

        // Act 2: the buyer, and somebody else, open the owner page.
        await buyer.GotoAsync("site-owner/" + entryId);
        await Assertions.Expect(buyer.Page.GetByText("Nothing on it is deleted.")).ToBeVisibleAsync();
        await CheckAsync(buyer, "suspended-site-owner-paused");
        await using var stranger = await _seller.OpenAsync(viewportName, isCustomer: true);
        await stranger.Page.GotoAsync(new Uri(_seller.Store.Address, "site-owner/" + entryId).ToString());
        await Assertions.Expect(stranger.Page.GetByText("This site doesn't belong to the account")).ToBeVisibleAsync();
        stranger.ClearProblems();
        await CheckAsync(stranger, "suspended-site-owner-stranger");

        // Act 3: a site whose setup is not done yet.
        await SetStateAsync(job.TenantName, TenantState.Initializing);
        await visitor.Page.ReloadAsync();
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "This site is being set up" })).ToBeVisibleAsync();
        await CheckHostPageAsync(visitor, "suspended-site-being-created");
        await SetStateAsync(job.TenantName, TenantState.Disabled);
    }

    private async Task<TenantProvisioningJob> SellAsync(SitePage buyer)
    {
        // Bought without the browser; the buying has its own journey.
        using var client = new HttpClient(new HttpClientHandler { CookieContainer = await GetCookiesAsync(buyer), AllowAutoRedirect = false }) { BaseAddress = _seller.Store.Address };
        var bought = await _seller.Store.BuySiteAsync(client, "site" + Guid.NewGuid().ToString("N")[..8]);
        await _seller.Store.RunProvisioningAsync();

        return await _seller.Store.FindJobAsync(bought.ItemId);
    }

    private async Task<CookieContainer> GetCookiesAsync(SitePage buyer)
    {
        var container = new CookieContainer();

        foreach (var cookie in await buyer.Page.Context.CookiesAsync([_seller.Store.Address.ToString()]))
        {
            container.Add(_seller.Store.Address, new Cookie(cookie.Name, cookie.Value, cookie.Path));
        }

        return container;
    }

    private Task<object> ChangeAsync(TenantProvisioningJob job, Func<ISubscriptionLifecycleService, Task> change)
        => _seller.Store.InStoreAsync<object>(async services =>
        {
            await change(services.GetRequiredService<ISubscriptionLifecycleService>());

            return job;
        });

    // The state only, as it is while another server sets the site up.
    private Task SetStateAsync(string tenantName, TenantState state)
    {
        _seller.Store.Host.GetSettings(tenantName).State = state;

        return Task.CompletedTask;
    }

    // The page answers 503, which the browser reports as a failed request.
    private static async Task CheckHostPageAsync(SitePage page, string name)
    {
        page.ClearProblems();
        await CheckAsync(page, name);
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await CheckAsync(page, name + "-dark");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
