using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Products;

/// <summary>
/// A shop where some products are for members only. A guest pages through full pages of the products they may open, and
/// the total, the pager and the filters are those of these products; a member sees them all.
/// </summary>
public sealed class ProductListingJourneyTests : IClassFixture<MembersShopFixture>
{
    private readonly SiteFixture _site;
    private readonly MembersShopFixture _shop;

    public ProductListingJourneyTests(SiteFixture site, MembersShopFixture shop)
    {
        _site = site;
        _shop = shop;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AGuest_PagesThroughFullPages_OfTheProductsTheyMayOpen(string viewportName)
    {
        // Arrange
        await using var page = await OpenShopAsync(viewportName);

        // Act
        await page.GotoAsync("shop");

        // Assert: a full page, and a total, a pager and filters without the members' products.
        await ExpectAsync(page, cards: 12, summary: "1–12 of 22 results", pages: 2);
        await Assertions.Expect(page.Page.Locator("input[name='brand']")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Page.Locator($"input[name='brand'][value='{MembersShop.MembersBrand}']")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("input[name='price_max']")).ToHaveAttributeAsync("placeholder", "39");
        await CheckAsync(page, "shop", "product-listing-guest");

        // Act: the next page, with the keyboard.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Next" }).FocusAsync();
        await page.Page.Keyboard.PressAsync("Enter");

        // Assert
        await ExpectAsync(page, cards: 10, summary: "13–22 of 22 results", pages: 2);
        await Assertions.Expect(page.Page.Locator(".product-listing-pager .page-item.active")).ToHaveTextAsync("2");
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Link, new() { Name = "Next" })).ToHaveCountAsync(0);

        // Act: a page only a member has, such as a shared link.
        await page.GotoAsync("shop?page=3");

        // Assert: the last page the guest has.
        await ExpectAsync(page, cards: 10, summary: "13–22 of 22 results", pages: 2);
        await Assertions.Expect(page.Page.Locator(".product-listing-pager .page-item.active")).ToHaveTextAsync("2");
        await CheckAsync(page, "shop?page=3", "product-listing-guest-last-page");

        // Act: the members' brand, by its address.
        await page.GotoAsync($"shop?brand={MembersShop.MembersBrand}");

        // Assert: the summary agrees with the message.
        await Assertions.Expect(page.Page.Locator("[data-product-listing-summary]")).ToHaveTextAsync("No results");
        await Assertions.Expect(page.Page.GetByText("No products match")).ToBeVisibleAsync();
        await CheckAsync(page, "shop?brand", "product-listing-guest-no-match");

        // Act
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.GotoAsync("shop");

        // Assert
        await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");
        await ExpectAsync(page, cards: 12, summary: "1–12 of 22 results", pages: 2);
        await CheckAsync(page, "shop in dark mode", "product-listing-guest-dark");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AMember_PagesThroughEveryProduct(string viewportName)
    {
        // Arrange
        await using var page = await OpenShopAsync(viewportName, MembersShopFixture.Member);

        // Act
        await page.GotoAsync("shop");

        // Assert
        await ExpectAsync(page, cards: 12, summary: "1–12 of 30 results", pages: 3);
        await Assertions.Expect(page.Page.Locator($"input[name='brand'][value='{MembersShop.MembersBrand}']")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Page.Locator("input[name='price_max']")).ToHaveAttributeAsync("placeholder", "530");
        await CheckAsync(page, "shop as a member", "product-listing-member");

        await page.GotoAsync("shop?page=3");
        await ExpectAsync(page, cards: 6, summary: "25–30 of 30 results", pages: 3);

        await page.GotoAsync($"shop?brand={MembersShop.MembersBrand}");
        await ExpectAsync(page, cards: MembersShop.MembersProducts, summary: "8 results", pages: 0);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task LoadMore_ShowsEveryProductOnce_AlsoWhenTheVisitorSignsInOrOutMeanwhile(string viewportName)
    {
        // Arrange
        await using var guest = await OpenShopAsync(viewportName);
        await using var member = await OpenShopAsync(viewportName, MembersShopFixture.Member);

        // Act: a guest loads the rest with the keyboard.
        await guest.GotoAsync("more");
        await guest.Page.GetByRole(AriaRole.Link, new() { Name = "Load more" }).PressAsync("Enter");

        // Assert: every product once, and the focus on the first one just added.
        await ExpectAsync(guest, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(guest.Page.GetByRole(AriaRole.Link, new() { Name = "Load more" })).ToHaveCountAsync(0);
        await Assertions.Expect(guest.Page.Locator(".product-card-title a").Nth(12)).ToBeFocusedAsync();
        await AssertNoCardTwiceAsync(guest);

        // Act: a member has two pages of three on screen when their session ends, and asks for the third.
        await member.GotoAsync("more");
        await LoadMoreAsync(member);
        await ExpectAsync(member, cards: 24, summary: "1–24 of 30 results");
        var session = (await member.Context.CookiesAsync())
            .Select(cookie => new Cookie { Name = cookie.Name, Value = cookie.Value, Domain = cookie.Domain, Path = cookie.Path })
            .ToArray();
        await member.Context.ClearCookiesAsync();
        await LoadMoreAsync(member);

        // Assert: every product a guest may open, once, and none of the members' products, nor their brand in the filters.
        await ExpectAsync(member, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(member.Page.Locator($"input[name='brand'][value='{MembersShop.MembersBrand}']")).ToHaveCountAsync(0);
        await Assertions.Expect(member.Page.Locator(".product-card").Filter(new() { HasText = MembersShop.MembersBrand })).ToHaveCountAsync(0);
        await AssertNoCardTwiceAsync(member);

        // Act: a guest signs in on another tab, then asks for more on this one.
        await guest.GotoAsync("more");
        await guest.Context.AddCookiesAsync(session);
        await LoadMoreAsync(guest);

        // Assert: the member's first two pages, with the members' products of both, and their brand in the filters.
        await ExpectAsync(guest, cards: 24, summary: "1–24 of 30 results");
        await Assertions.Expect(guest.Page.Locator($"input[name='brand'][value='{MembersShop.MembersBrand}']")).ToHaveCountAsync(1);
        await Assertions.Expect(guest.Page.Locator(".product-card").Filter(new() { HasText = MembersShop.MembersBrand })).ToHaveCountAsync(6);
        await AssertNoCardTwiceAsync(guest);

        // Act: and the rest.
        await LoadMoreAsync(guest);

        // Assert
        await ExpectAsync(guest, cards: 30, summary: "1–30 of 30 results");
        await AssertNoCardTwiceAsync(guest);

        // Act: a member reads the first page when their session ends, and the next page loads by itself, as with infinite scroll.
        await member.Context.AddCookiesAsync(session);
        await member.GotoAsync("more");
        var card = member.Page.Locator(".product-card").Filter(new() { HasText = "Lantern 05" });
        await card.EvaluateAsync("card => card.visitorPicked = true");
        await card.GetByRole(AriaRole.Link).FocusAsync();
        await member.Context.ClearCookiesAsync();
        await member.Page.EvaluateAsync("document.querySelector('[data-product-listing-next]').click()");

        // Assert: the card they are on stays, with the focus and what they did on it.
        await ExpectAsync(member, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(card.GetByRole(AriaRole.Link)).ToBeFocusedAsync();
        Assert.True(await card.EvaluateAsync<bool>("card => card.visitorPicked === true"));

        // Act: the same, when the card they are on has another place in the list by now.
        await member.Context.AddCookiesAsync(session);
        await member.GotoAsync("more");
        await member.Page.Locator(".product-listing-results").EvaluateAsync("results => results.prepend(results.lastElementChild)");
        await card.GetByRole(AriaRole.Link).FocusAsync();
        await member.Context.ClearCookiesAsync();
        await member.Page.EvaluateAsync("document.querySelector('[data-product-listing-next]').click()");

        // Assert: the products are in their order, and the focus moved along with the card.
        await ExpectAsync(member, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(member.Page.Locator(".product-card-title a").First).ToHaveTextAsync("Lantern 01");
        await Assertions.Expect(card.GetByRole(AriaRole.Link)).ToBeFocusedAsync();

        // Act: the same on a members' product, which goes away.
        await member.Context.AddCookiesAsync(session);
        await member.GotoAsync("more");
        await member.Page.GetByRole(AriaRole.Link, new() { Name = "Lantern 06" }).FocusAsync();
        await member.Context.ClearCookiesAsync();
        await member.Page.EvaluateAsync("document.querySelector('[data-product-listing-next]').click()");

        // Assert: the focus is on the product that took its place, the sixth.
        await ExpectAsync(member, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(member.Page.Locator(".product-card-title a").Nth(5)).ToBeFocusedAsync();

        // Act: a page opened directly, whose visitor signs out and asks for the next one.
        await member.Context.AddCookiesAsync(session);
        await member.GotoAsync("more?page=2");
        await ExpectAsync(member, cards: 12, summary: "13–24 of 30 results");
        await member.Context.ClearCookiesAsync();
        await LoadMoreAsync(member);

        // Assert: that page and the ones after it, of the products a guest may open.
        await ExpectAsync(member, cards: 10, summary: "13–22 of 22 results");
        await AssertNoCardTwiceAsync(member);
        Assert.Empty(guest.Problems.Concat(member.Problems));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task LoadMore_IsLeftOut_WhenTheVisitorChangesTheListingMeanwhile(string viewportName)
    {
        // Arrange: the second page takes a while.
        await using var guest = await OpenShopAsync(viewportName);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var leftOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Page.RequestFailed += (_, request) =>
        {
            if (request.Url.Contains("page=2", StringComparison.Ordinal))
            {
                leftOut.TrySetResult();
            }
        };
        await guest.Page.RouteAsync(address => address.Contains("page=2", StringComparison.Ordinal), async route =>
        {
            asked.TrySetResult();
            await answer.Task;
            await route.ContinueAsync();
        });
        await guest.GotoAsync("more");

        // Act: the visitor picks the list layout while it loads.
        await LoadMoreAsync(guest);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await guest.Page.GetByRole(AriaRole.Link, new() { Name = "List", Exact = true }).ClickAsync();

        // Assert: the browser gives up on the page, which belongs to the listing as it was.
        await leftOut.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        answer.SetResult();
        await Assertions.Expect(guest.Page.Locator(".product-card-row")).ToHaveCountAsync(12);
        await ExpectAsync(guest, cards: 12, summary: "1–12 of 22 results");
        Assert.Contains("view=list", guest.Page.Url, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("page=2", guest.Page.Url, StringComparison.Ordinal);
        Assert.Contains("page=2", Assert.Single(guest.Problems), StringComparison.Ordinal);
        guest.ClearProblems();

        // Act: and asks for more of the listing they picked.
        await LoadMoreAsync(guest);

        // Assert
        await ExpectAsync(guest, cards: 22, summary: "1–22 of 22 results");
        await Assertions.Expect(guest.Page.Locator(".product-card-row")).ToHaveCountAsync(22);
        await AssertNoCardTwiceAsync(guest);
        Assert.Empty(guest.Problems);
    }

    private static Task LoadMoreAsync(SitePage page)
        => page.Page.GetByRole(AriaRole.Link, new() { Name = "Load more" }).ClickAsync();

    private static async Task ExpectAsync(SitePage page, int cards, string summary, int? pages = null)
    {
        await Assertions.Expect(page.Page.Locator("[data-product-listing-summary]")).ToHaveTextAsync(summary);
        await Assertions.Expect(page.Page.Locator(".product-card")).ToHaveCountAsync(cards);

        if (pages is { } count)
        {
            // Each page's number, between Previous and Next.
            await Assertions.Expect(page.Page.Locator(".product-listing-pager .page-item")).ToHaveCountAsync(count == 0 ? 0 : count + 2);
        }
    }

    private static async Task AssertNoCardTwiceAsync(SitePage page)
    {
        var titles = await page.Page.Locator(".product-card-title").AllInnerTextsAsync();

        Assert.Equal(titles.Distinct(StringComparer.Ordinal).Count(), titles.Count);
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        await page.ScreenshotAsync(screenshot);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private async Task<SitePage> OpenShopAsync(string viewportName, string userName = null)
    {
        if (_shop.Tenant is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var page = await _site.OpenAsync(_shop.Tenant.BaseAddress, Viewport.Named(viewportName));

        if (userName is not null)
        {
            await page.SignInAsync(userName, TestSiteLogin.Password);
        }

        return page;
    }
}
