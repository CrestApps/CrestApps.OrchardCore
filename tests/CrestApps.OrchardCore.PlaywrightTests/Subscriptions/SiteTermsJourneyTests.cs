using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// The terms of a store that sells sites: staff approve a text, a buyer accepts it at checkout, and is asked again when it
/// changed.
/// </summary>
public sealed class SiteTermsJourneyTests : IClassFixture<SellerStoreFixture>, IAsyncLifetime
{
    private const string TermsId = "4terms00000000000000000001";

    private readonly SellerStoreFixture _seller;

    public SiteTermsJourneyTests(SellerStoreFixture seller)
    {
        _seller = seller;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    public async ValueTask InitializeAsync()
    {
        if (_seller.Store.Host is null)
        {
            return;
        }

        await _seller.Store.Host.EnableFeaturesAsync(ParentStoreFixture.Store, SubscriptionConstants.Features.SiteTerms);
        await _seller.Store.Host.RunRecipeAsync(ParentStoreFixture.Store, new JsonObject
        {
            ["name"] = "SiteTerms",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "WaiverDocuments",
                ["Documents"] = new JsonArray(
                    Document(TermsId, "Terms of service", "What you may do with your site, what we do for you, and what it costs."),
                    Document("4terms00000000000000000002", "Privacy notice", "What we know about you, why, and for how long."),
                    Document("4terms00000000000000000003", "Data processing terms", "How we handle the data of the people who use your site.")),
            }),
        });
    }

    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ABuyer_AcceptsTheTerms_AndIsAskedAgainWhenStaffChangeThem(string viewportName)
    {
        await using var staff = await _seller.OpenAsync(viewportName, isCustomer: false);
        var name = "buyer" + Guid.NewGuid().ToString("N")[..8];
        await using var buyer = await _seller.OpenAsync(viewportName, isCustomer: true, name);
        var page = buyer.Page;

        // Act 1: staff see that the texts aren't approved.
        await staff.GotoAsync("Admin/Waivers");
        await Assertions.Expect(staff.Page.GetByText("Not approved for site sales").First).ToBeVisibleAsync();
        await CheckAsync(staff, "site-terms-documents");

        // Act 2: the buyer chooses a site and forgets the box.
        await buyer.GotoAsync($"Subscription/Signup/{SoldSiteStore.PlanId}");
        await page.GetByRole(AriaRole.Button, new() { Name = "Continue to checkout" }).ClickAsync();
        await page.GetByLabel("Site name").FillAsync("Riverside Training");
        await page.GetByLabel("Address").FillAsync("site" + Guid.NewGuid().ToString("N")[..8]);
        await page.GetByLabel("E-mail").FillAsync("ann@example.com");
        await page.Locator("summary", new() { HasText = "Terms of service" }).ClickAsync();
        await Assertions.Expect(page.GetByText("What you may do with your site")).ToBeVisibleAsync();
        await CheckAsync(buyer, "site-terms-checkout");
        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.ReloadAsync();
        await CheckAsync(buyer, "site-terms-checkout-dark");
        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await page.ReloadAsync();
        await page.GetByLabel("Site name").FillAsync("Riverside Training");
        await page.GetByLabel("Address").FillAsync("site" + Guid.NewGuid().ToString("N")[..8]);
        await page.GetByLabel("E-mail").FillAsync("ann@example.com");
        await page.GetByLabel("I have read these texts and I accept them.").CheckAsync();
        await page.Locator("form[action*='Checkout'] button[type='submit']").Last.ClickAsync();
        await page.WaitForURLAsync("**/Payment");

        // Act 3: they pay, and read what they accepted.
        using (var client = new HttpClient(new HttpClientHandler { CookieContainer = await GetCookiesAsync(buyer), AllowAutoRedirect = false }) { BaseAddress = _seller.Store.Address })
        {
            var checkoutId = new Uri(page.Url).AbsolutePath.Split('/')[^2];
            var (status, body) = await ParentStoreFixture.BeginPaymentAsync(client, checkoutId);
            Assert.True(status == HttpStatusCode.OK, body);
            await _seller.Store.FinishAsync(client, checkoutId);
        }

        await buyer.GotoAsync("Admin/my-sites");
        await page.GetByRole(AriaRole.Link, new() { Name = "Terms you accepted" }).ClickAsync();
        await Assertions.Expect(page.GetByText("accepted on").First).ToBeVisibleAsync();
        await CheckAsync(buyer, "site-terms-accepted");

        // Act 4: staff change the text and approve it.
        await staff.GotoAsync("Admin/Waivers/edit/" + TermsId);
        await staff.Page.GetByLabel("Text", new() { Exact = false }).First.FillAsync($"<p>What you may do with your site, for {viewportName}.</p>");
        await staff.Page.GetByLabel("The text above is approved for live sales").CheckAsync();
        await CheckAsync(staff, "site-terms-document");
        await staff.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await Assertions.Expect(staff.Page.Locator(".message-success")).ToBeVisibleAsync();

        // Act 5: the buyer signs in again and is asked at their sites.
        await page.Context.ClearCookiesAsync();
        await buyer.SignInAsync(name, TestSiteLogin.Password);
        await buyer.GotoAsync("Admin/my-sites");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Our terms have changed" })).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Privacy notice")).ToHaveCountAsync(0);
        await CheckAsync(buyer, "site-terms-changed");
        await page.Locator("summary", new() { HasText = "Terms of service" }).ClickAsync();
        await page.GetByLabel("I have read these texts and I accept them.").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Accept" }).ClickAsync();

        // Assert
        await Assertions.Expect(page).ToHaveTitleAsync(new System.Text.RegularExpressions.Regex("My sites"));
        Assert.Empty(buyer.Problems);
        Assert.Empty(staff.Problems);
    }

    private static JsonObject Document(string id, string name, string text)
        => new()
        {
            ["ItemId"] = id,
            ["Name"] = name,
            ["SignatureMethods"] = "Click",
            ["AskOnlyWhereNeeded"] = true,
            ["Versions"] = new JsonArray(new JsonObject { ["Number"] = 1, ["Body"] = $"<h3>{name}</h3><p>{text}</p>", ["RequiresResign"] = true, ["PublishedUtc"] = "2027-01-01T00:00:00Z" }),
            ["Properties"] = new JsonObject { ["SiteTermsMetadata"] = new JsonObject { ["AskBuyers"] = true } },
        };

    private async Task<CookieContainer> GetCookiesAsync(SitePage buyer)
    {
        var container = new CookieContainer();

        foreach (var cookie in await buyer.Page.Context.CookiesAsync([_seller.Store.Address.ToString()]))
        {
            container.Add(_seller.Store.Address, new System.Net.Cookie(cookie.Name, cookie.Value, cookie.Path));
        }

        return container;
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
