using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Calendars;

/// <summary>
/// Whoever manages a calendar makes its subscription address, shares it, and replaces or removes it. After the site lost its
/// data protection keys the page said that there was no address, and offered no way to remove the one people still used (#1800).
/// </summary>
public sealed class SubscriptionAddressJourneyTests
{
    private const string CalendarId = "4clinicholidays0000000000a";
    private const string AddressPage = "Admin/calendars/" + CalendarId + "/feed";

    private readonly SiteFixture _site;

    public SubscriptionAddressJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Manager_IsToldOfAnAddressTheSiteCantShow_AndCanRemoveIt(string viewportName)
    {
        // Arrange: an address that was made and shared.
        var tenant = await CreateSiteAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync(AddressPage);
        await Assertions.Expect(page.Page.GetByText("The calendar has no subscription address yet.")).ToBeVisibleAsync();
        await Assertions.Expect(ActionBar(page).GetByText("Remove the address")).ToHaveCountAsync(0);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Make an address" }).ClickAsync();
        var given = await page.Page.Locator("#feed-url").InputValueAsync();
        Assert.Equal(HttpStatusCode.OK, await GetAsync(given));

        // Act: the site loses its keys.
        await _site.Host.LoseDataProtectionKeysAsync(tenant.Name);
        await page.Context.ClearCookiesAsync();
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync(AddressPage);

        // Assert
        await Assertions.Expect(page.Page.Locator(".alert-warning")).ToContainTextAsync("The calendar has a subscription address, but this site can't show it any more.");
        await Assertions.Expect(page.Page.GetByText("The calendar has no subscription address yet.")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Button, new() { Name = "Make a new address" })).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.OK, await GetAsync(given));
        await page.ScreenshotAsync("calendar-address-hidden");
        PageAssert.NoFindings(AddressPage, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

        // The address can be removed without ever being shown. At phone width the button is in the bar's menu.
        var remove = ActionBar(page).Locator("button[name='remove']").Locator("visible=true");

        if (await remove.CountAsync() == 0)
        {
            await ActionBar(page).Locator("[data-bs-toggle='dropdown']").ClickAsync();
        }

        await remove.First.ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The subscription address has been removed.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("The calendar has no subscription address yet.")).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.NotFound, await GetAsync(given));
        Assert.Empty(page.Problems);
    }

    private static ILocator ActionBar(SitePage page)
        => page.Page.Locator(".action-bar-bottom");

    private static async Task<HttpStatusCode> GetAsync(string address)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private async Task<TestTenant> CreateSiteAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, CalendarsConstants.Features.Feeds);

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "SubscriptionAddress",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = CalendarsConstants.RecipeStepName,
                ["Calendars"] = new JsonArray(new JsonObject { ["ItemId"] = CalendarId, ["Name"] = "Clinic holidays", ["Type"] = "General" }),
            }),
        });

        return tenant;
    }
}
