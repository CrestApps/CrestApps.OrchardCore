using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Orders;

/// <summary>
/// A customer who started too many checkouts in an hour gets a page that says so and when to try again, in place of a JSON
/// text (#1801): the cart, a quote request and the links that pay an order.
/// </summary>
public sealed class RefusedOrderJourneyTests
{
    private readonly SiteFixture _site;

    public RefusedOrderJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACheckoutOverTheLimit_KeepsTheCartPage(string viewportName)
    {
        // Arrange: the customer has started the one checkout they may, and has a bag in their cart.
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);
        await AddToCartAsync(customer);
        await customer.GotoAsync("cart");

        // Act
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Checkout"));

        // Assert: the cart is there, as it was, with its button for when the wait is over.
        await RefusedPage.CheckAsync(customer, answer, "Your checkout isn't started", "cart-refused");
        await Assertions.Expect(customer.Page.Locator(".product-cart-line")).ToHaveCountAsync(1);
        await Assertions.Expect(customer.Page.Locator(".product-cart-line")).ToContainTextAsync("Contoso Tote Bag");
        await Assertions.Expect(RefusedPage.Button(customer, "Checkout")).ToBeEnabledAsync();
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Link, new() { Name = "Request a quote" })).ToBeVisibleAsync();
    }

    /// <summary>
    /// The refused checkout shows the cart at the checkout's own address, and the form of a product the cart recommends
    /// returns to the address it was on: that leads to the cart, not to an error page.
    /// </summary>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AProductAddedFromTheRefusedCart_LeadsToTheCart(string viewportName)
    {
        // Arrange
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);
        await AddToCartAsync(customer, CheckoutLimitStore.RecommendingProductPath);
        await customer.GotoAsync("cart");
        var refused = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Checkout"));
        Assert.Equal(429, refused.Status);
        customer.ClearProblems();

        // Act: a script of the site adds the product in place; submit() posts the form as a browser without scripts does.
        var recommended = customer.Page.Locator(".product-card-strip form.product-add-to-cart").First;
        await customer.Page.RunAndWaitForResponseAsync(() => recommended.EvaluateAsync("form => form.submit()"), response => response.Request.Method == "POST");

        // Assert
        await Assertions.Expect(customer.Page).ToHaveURLAsync(new Regex("/cart$"));
        await Assertions.Expect(customer.Page.Locator(".product-cart-line")).ToHaveCountAsync(2);
        Assert.Empty(customer.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AQuoteRequestOverTheLimit_KeepsTheFormAndWhatWasTyped(string viewportName)
    {
        // Arrange
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);
        await AddToCartAsync(customer);
        await customer.GotoAsync("cart/quote");
        await customer.Page.GetByLabel("Your message").FillAsync("Fifty bags by the first of March, please.");
        await customer.Page.GetByLabel("Purchase order number").FillAsync("PO-2041");

        // Act
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Send the request"));

        // Assert
        await RefusedPage.CheckAsync(customer, answer, "Your request isn't sent", "quote-refused");
        await Assertions.Expect(customer.Page.GetByLabel("Your message")).ToHaveValueAsync("Fifty bags by the first of March, please.");
        await Assertions.Expect(customer.Page.GetByLabel("Purchase order number")).ToHaveValueAsync("PO-2041");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayLinkOverTheLimit_SaysWhenToTryAgain_AndLeadsToTheOrder(string viewportName)
    {
        // Arrange
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, userName) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        var (payLink, accountPayLink) = await store.CreateOrderAsync(userName);
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);

        // Act and assert 1: the link in the store's e-mail.
        var answer = await customer.GotoAsync(payLink);

        await RefusedPage.CheckAsync(customer, answer, "This order can't be paid right now", "order-pay-refused");
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Link, new() { Name = "Try again" })).ToBeVisibleAsync();
        await OpenTheOrderAsync(customer);

        // Act 2: the button on the order's page in the customer's account.
        await customer.GotoAsync(accountPayLink[..^"/pay".Length]);
        answer = await customer.Page.RunAndWaitForResponseAsync(
            () => customer.Page.GetByRole(AriaRole.Link, new() { Name = "Pay now" }).ClickAsync(),
            response => response.Url.EndsWith("/pay", StringComparison.Ordinal));
        await customer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert 2
        await RefusedPage.CheckAsync(customer, answer, "This order can't be paid right now", "order-pay-refused-account");
        await OpenTheOrderAsync(customer);
        Assert.EndsWith(accountPayLink[..^"/pay".Length], customer.Page.Url, StringComparison.Ordinal);
    }

    private static async Task AddToCartAsync(SitePage customer, string productPath = CheckoutLimitStore.ProductPath)
    {
        await customer.GotoAsync(productPath);
        await RefusedPage.PostAsync(customer, customer.Page.Locator("form.product-add-to-cart button[type=submit]").First);
    }

    private static async Task OpenTheOrderAsync(SitePage customer)
    {
        await customer.Page.GetByRole(AriaRole.Link, new() { Name = "View the order" }).ClickAsync();
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Heading, new() { NameString = "Order LIMIT-" })).ToBeVisibleAsync();
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Link, new() { Name = "Pay now" })).ToBeVisibleAsync();
    }
}
