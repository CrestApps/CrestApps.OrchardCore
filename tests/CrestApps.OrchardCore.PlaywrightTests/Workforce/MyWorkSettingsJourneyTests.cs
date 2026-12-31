using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Workforce;

/// <summary>
/// A worker reads their own settings in My work (#1800): which of their devices get push notifications, and which one made room
/// for a new one; and that their calendar address still works when the site can't show it any more.
/// </summary>
/// <remarks>
/// A test browser reaches no push service, so only the browser's own subscribe call is answered here. The button, the page's
/// script, the request and the list are the site's.
/// </remarks>
public sealed class MyWorkSettingsJourneyTests
{
    private const string SettingsPage = "Admin/my-work/settings";
    private const string Limit = "CrestApps_Workforce:WebPush:MaxSubscriptionsPerWorker";

    private readonly SiteFixture _site;

    public MyWorkSettingsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Worker_IsToldWhichDeviceANewOneReplaced_AndWhichOnesGetNothing(string viewportName)
    {
        // Arrange: a site that allows two devices, and a worker with two.
        var tenant = await CreateSiteAsync();
        await _site.Host.ConfigureTenantAsync(tenant.Name, (Limit, "2"));
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await TurnOnAsync(page, "Laptop <b>one</b>");
        await TurnOnAsync(page, "Phone");
        var card = page.Page.Locator(".card").Filter(new() { HasText = "Push notifications on this device" });
        await Assertions.Expect(card).ToContainTextAsync("You can get notifications on up to 2 devices.");
        await Assertions.Expect(page.Page.Locator(".toast, .message")).ToHaveCountAsync(0);

        // Act
        await TurnOnAsync(page, "Tablet");

        // Assert: the device that was replaced is named, as text, and is gone from the list.
        await Assertions.Expect(page.Page.GetByText("so they are off now for the oldest: Laptop <b>one</b>.")).ToBeVisibleAsync();
        await Assertions.Expect(card.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(2);
        await Assertions.Expect(page.Page.Locator("#push-status")).ToHaveTextAsync("Push notifications are on for this device.");
        await page.ScreenshotAsync("my-work-device-replaced");
        await AssertPageAsync(page);

        // The replaced device asks: its browser still has the subscription, but the site forgot it.
        await OpenAsDeviceAsync(page, "Laptop <b>one</b>");
        await Assertions.Expect(page.Page.Locator("#push-status")).ToContainTextAsync("Push notifications are off for this device");

        // The site allows one device from now on, and not the browser of that one.
        await _site.Host.ConfigureTenantAsync(tenant.Name, (Limit, "1"), ("CrestApps_Workforce:WebPush:AllowedHosts:0", "*.push.apple.com"));
        await OpenAsDeviceAsync(page, "Phone");
        await Assertions.Expect(card).ToContainTextAsync("You can get notifications on one device.");
        await Assertions.Expect(card.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "Tablet" })).ToContainTextAsync("Gets no notifications: this site no longer sends them to this browser.");
        await Assertions.Expect(card.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "Phone" })).ToContainTextAsync("Gets no notifications: only your newest device does.");
        await Assertions.Expect(page.Page.Locator("#push-status")).ToHaveTextAsync("This device gets no notifications. The list below says why.");
        await page.ScreenshotAsync("my-work-devices-skipped");
        await AssertPageAsync(page);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Worker_KeepsTheirCalendarAddress_WhenTheSiteCantShowIt_UntilTheyMakeANewOne(string viewportName)
    {
        // Arrange: a worker whose calendar app has the address, on a site that then loses its data protection keys.
        var tenant = await CreateSiteAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync(SettingsPage);
        var given = await page.Page.Locator("#feed-url").InputValueAsync();
        Assert.Equal(HttpStatusCode.OK, await GetAsync(given));
        await _site.Host.LoseDataProtectionKeysAsync(tenant.Name);
        await page.Context.ClearCookiesAsync();
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        page.ClearProblems();

        // Act
        var response = await page.GotoAsync(SettingsPage);

        // Assert: the page opens and says so, and looking changed nothing.
        Assert.Equal(200, response.Status);
        var card = page.Page.Locator("#calendar");
        await Assertions.Expect(card).ToContainTextAsync("You have a calendar address, but this site can't show it any more.");
        await Assertions.Expect(page.Page.Locator("#feed-url")).ToHaveCountAsync(0);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(given));

        // It can't sign a push notification without the keys either.
        await Assertions.Expect(page.Page.GetByText("This site can't send push notifications any more, so none of your devices gets them.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("#push-on")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.GetByText("You can get notifications on")).ToHaveCountAsync(0);
        await page.ScreenshotAsync("my-work-address-hidden");
        await AssertPageAsync(page);

        // The worker makes a new one, which stops the old one.
        await card.GetByRole(AriaRole.Button, new() { Name = "Make a new address" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Your calendar address has been replaced.")).ToBeVisibleAsync();
        var made = await page.Page.Locator("#feed-url").InputValueAsync();
        Assert.NotEqual(given, made);
        Assert.Equal(HttpStatusCode.NotFound, await GetAsync(given));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(made));
        Assert.Empty(page.Problems);
    }

    private static async Task AssertPageAsync(SitePage page)
        => PageAssert.NoFindings(SettingsPage, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

    private static async Task<HttpStatusCode> GetAsync(string address)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    // A site of its own with a worker: the administrator, who may use My work.
    private async Task<TestTenant> CreateSiteAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, WorkforceConstants.Features.Portal);

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "MyWorkSettings",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = StaffConstants.RecipeStepName,
                ["Staff"] = new JsonArray(new JsonObject { ["displayName"] = "Jordan Lee", ["userName"] = TestSiteLogin.UserName, ["employeeNumber"] = "1002" }),
            }),
        });

        return tenant;
    }

    // Opens the settings on a device whose browser has a push subscription. The headless browser has no push at all.
    private static async Task OpenAsDeviceAsync(SitePage page, string device)
    {
        var endpoint = JsonSerializer.Serialize("https://fcm.googleapis.com/fcm/send/" + Uri.EscapeDataString(device));

        // Runs before the page's scripts; the one added last wins.
        await page.Page.AddInitScriptAsync($$"""
            (() => {
                const subscription = { endpoint: {{endpoint}}, toJSON: () => ({ endpoint: {{endpoint}}, keys: { p256dh: 'BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM', auth: 'tBHItJI5svbpez7KI4CCXg' } }) };
                window.PushManager ??= class { };
                const pushManager = { getSubscription: async () => subscription, subscribe: async () => subscription };
                Object.defineProperty(ServiceWorkerRegistration.prototype, 'pushManager', { configurable: true, get: () => pushManager });
                Notification.requestPermission = async () => 'granted';
            })();
            """);
        await page.Page.SetExtraHTTPHeadersAsync(new Dictionary<string, string> { ["User-Agent"] = device });
        await page.GotoAsync(SettingsPage);
    }

    // The page reloads by itself once the site has the device.
    private static async Task TurnOnAsync(SitePage page, string device)
    {
        await OpenAsDeviceAsync(page, device);
        await Assertions.Expect(page.Page.Locator("#push-on")).ToBeEnabledAsync();
        await page.Page.Locator("#push-on").ClickAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Listitem).Filter(new() { HasText = device })).ToBeVisibleAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }
}
