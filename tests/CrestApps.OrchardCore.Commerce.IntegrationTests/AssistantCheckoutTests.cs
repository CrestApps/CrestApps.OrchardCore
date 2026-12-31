using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using OrchardCore.ContentManagement;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A shopper with no account buys through the store's own assistant (#1787): the assistant starts the checkout, and the
/// link it gives must open the checkout in the shopper's browser, once, and in nobody else's.
/// </summary>
[Collection(CommerceApiCollection.Name)]
public sealed class AssistantCheckoutTests
{
    // The headings of the link's page: for a browser that may take the checkout, and for one that may not.
    private const string ContinuePage = "Continue your checkout";
    private const string RefusedPage = "This checkout can't be opened here";

    private readonly CommerceApiFixture _fixture;

    public AssistantCheckoutTests(CommerceApiFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// The request that runs the assistant is not the shopper's browser: a text provider's webhook, a chat connection whose
    /// response has already started, or the call of an MCP client that keeps a session, which the MCP library also runs in
    /// a service scope of its own that nothing else saves. The client may sign in with a key that acts as a role: that is
    /// still not the shopper.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task TheLink_FromARequestThatIsNotTheShoppersBrowser_GivesTheCheckoutToTheShopperOnce(bool responseStarted, bool inAScopeOfItsOwn, bool withAKey)
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request { ResponseStarted = responseStarted, InAScopeOfItsOwn = inAScopeOfItsOwn, WithAKey = withAKey });
        using var shopper = await CreateBrowserAsync();
        using var other = await CreateBrowserAsync();

        // Fetching the link, as a link preview does, gives the checkout to nobody: the page asks to continue.
        Assert.Contains(ContinuePage, await ReadAsync(other, link), StringComparison.Ordinal);

        var page = await ReadAsync(shopper, link);

        Assert.Contains(ContinuePage, page, StringComparison.Ordinal);

        var step = await ContinueAsync(shopper, link, page);

        Assert.Equal(HttpStatusCode.OK, (await shopper.GetAsync(step, TestContext.Current.CancellationToken)).StatusCode);

        // It was given once: the link opened by anyone else shows nothing of it, and neither does its address.
        Assert.Contains(RefusedPage, await ReadAsync(other, link), StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.OK, (await other.GetAsync(step, TestContext.Current.CancellationToken)).StatusCode);

        // The shopper's own browser goes straight back to it.
        using var again = await shopper.GetAsync(link, TestContext.Current.CancellationToken);

        Assert.Equal(step, again.Headers.Location?.ToString());
    }

    /// <summary>
    /// An in-page assistant (WebMCP) runs in the page the shopper has open, so the checkout is that browser's from the
    /// start and the link never offers it to another one, not even before the shopper opens it.
    /// </summary>
    [Fact]
    public async Task TheLink_FromTheShoppersOwnPage_OpensOnlyInThatBrowser()
    {
        var (link, cookies, _) = await AskTheAssistantAsync(new Request { FromTheShoppersPage = true });
        using var other = await CreateBrowserAsync();

        Assert.Contains(RefusedPage, await ReadAsync(other, link), StringComparison.Ordinal);

        using var shopper = await CreateBrowserAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, link);

        request.Headers.Add(HeaderNames.Cookie, cookies);

        using var opened = await shopper.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
    }

    /// <summary>
    /// A chat turn or a web request saves the checkout when it ends, and in a scope that nothing saves the tool's checkout
    /// is committed as it is made. Either way it is stored once, also when the scope is saved as well (#1819).
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TheCheckout_IsStoredOnce(bool inAScopeOfItsOwn, bool scopeIsSavedToo)
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request { InAScopeOfItsOwn = inAScopeOfItsOwn, ScopeIsSavedToo = scopeIsSavedToo });

        await _fixture.InTenantAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var checkoutId = ReadCheckoutId(services, link);
            var checkouts = await session.Query<AgentCheckout, AgentCheckoutIndex>(index => index.ItemId == checkoutId, collection: AgenticCommerceStorage.CollectionName).ListAsync(TestContext.Current.CancellationToken);
            var checkout = Assert.Single(checkouts);

            Assert.Equal(1, await session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == checkout.CheckoutSessionId).CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1, await session.Query<Order, OrderIndex>(index => index.ItemId == checkout.OrderId, collection: OrderConstants.CollectionName).CountAsync(TestContext.Current.CancellationToken));
        });
    }

    /// <summary>
    /// A checkout keeps the address and browser of the guest who starts it. Those of a text provider, an MCP client or a
    /// staff member who only runs the assistant aren't the shopper's; the shopper's own page's are.
    /// </summary>
    [Theory]
    [InlineData(false, false, null, null)]
    [InlineData(false, true, null, null)]
    [InlineData(true, false, "203.0.113.9", "Request/1.0")]
    public async Task TheCheckout_KeepsTheAddressAndBrowserOfTheShopperOnly(bool fromTheShoppersPage, bool responseStarted, string address, string browser)
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request { FromTheShoppersPage = fromTheShoppersPage, ResponseStarted = responseStarted });

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(ReadCheckoutId(services, link), TestContext.Current.CancellationToken);
            var session = await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(checkout.CheckoutSessionId, TestContext.Current.CancellationToken);

            Assert.Equal((address, browser), (session.IPAddress, session.AgentInfo));
        });
    }

    /// <summary>
    /// Prices are read from the request's user. An MCP client's key that acts as a role isn't the shopper, so the shopper
    /// pays a visitor's price, not the role's.
    /// </summary>
    [Fact]
    public async Task TheOrder_IsPricedForTheShopper_NotForTheRoleOfTheAssistantsKey()
    {
        using var client = _fixture.CreateClient();
        var productId = await GuestCheckoutApiTests.FindPurchasableAsync(client);

        await _fixture.InTenantAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var product = await contents.GetAsync(productId, VersionOptions.DraftRequired);

            product.Alter<ProductPart>(part => part.RoleDiscounts = [new ProductRoleDiscount { Role = "Staff", PercentOff = 50m }]);

            await contents.PublishAsync(product);
        });

        // The client isn't signed in, so this is a visitor's price of the same product.
        var product = await client.GetAsync("products/" + productId);
        var (_, _, total) = await AskTheAssistantAsync(new Request { WithAKey = true, ProductId = productId });

        Assert.Equal(product.Json["price"]["amount"].GetValue<decimal>(), total);
    }

    /// <summary>
    /// A shopper who asked by text or through an outside assistant, and signs in before they press Continue, buys with
    /// their account: the checkout is theirs and so is its order.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AShopperWhoSignsInAndContinues_HasTheOrderInTheirAccount(bool withAKey)
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request { WithAKey = withAKey });

        Assert.Equal(new Owners(null, null), await ReadOwnersAsync(link));

        var (userId, browser) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (browser)
        {
            await ContinueAsync(browser, link, await ReadAsync(browser, link));
        }

        Assert.Equal(new Owners(userId, userId), await ReadOwnersAsync(link));
    }

    [Fact]
    public async Task AGuestWhoContinues_HasAnOrderWithoutAnAccount()
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request());

        using var browser = await CreateBrowserAsync();
        await ContinueAsync(browser, link, await ReadAsync(browser, link));

        Assert.Equal(new Owners(null, null), await ReadOwnersAsync(link));
    }

    /// <summary>
    /// An order that has a user keeps them, and one that was paid is left to the store's own check of the buyer's email
    /// address (Find your order).
    /// </summary>
    [Theory]
    [InlineData("somebody", CheckoutSessionStatus.Pending)]
    [InlineData(null, CheckoutSessionStatus.Completed)]
    public async Task AnOrderThatHasAUserOrIsPaid_StaysAsItIs(string userId, CheckoutSessionStatus status)
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request());

        await ChangeAsync(link, (_, order, session) =>
        {
            order.UserId = userId;
            session.Status = status;
        });

        var (customerId, browser) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (browser)
        {
            await ContinueAsync(browser, link, await ReadAsync(browser, link));
        }

        var owners = await ReadOwnersAsync(link);

        Assert.Equal(userId, owners.Order);
        Assert.Equal(customerId, owners.Session);
    }

    [Fact]
    public async Task ACheckoutThatIsSomebodys_StaysTheirs()
    {
        var (link, _, _) = await AskTheAssistantAsync(new Request());

        await ChangeAsync(link, (checkout, order, session) => checkout.UserId = order.UserId = session.OwnerId = "somebody");

        var (_, browser) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (browser)
        {
            Assert.Contains(RefusedPage, WebUtility.HtmlDecode(await ReadAsync(browser, link)), StringComparison.Ordinal);
        }

        Assert.Equal(new Owners("somebody", "somebody"), await ReadOwnersAsync(link));
    }

    /// <summary>
    /// The checkout is given once, with its order, however close together two people press Continue.
    /// </summary>
    [Fact]
    public async Task ContinuePressedTwiceAtOnce_GivesTheCheckoutAndItsOrderToOnePerson()
    {
        var (firstId, first) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);
        var (secondId, second) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (first)
        using (second)
        {
            for (var round = 0; round < 8; round++)
            {
                var (link, _, _) = await AskTheAssistantAsync(new Request());
                var pages = await Task.WhenAll(ReadAsync(first, link), ReadAsync(second, link));

                using var one = Continue(pages[0]);
                using var other = Continue(pages[1]);

                var answers = await Task.WhenAll(
                    first.PostAsync(link, one, TestContext.Current.CancellationToken),
                    second.PostAsync(link, other, TestContext.Current.CancellationToken));
                var owners = await ReadOwnersAsync(link);
                var winner = answers[0].StatusCode == HttpStatusCode.Redirect ? firstId : secondId;

                Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Redirect);
                Assert.Equal(new Owners(winner, winner), owners);

                Array.ForEach(answers, answer => answer.Dispose());
            }
        }

        static FormUrlEncodedContent Continue(string page)
            => new(new Dictionary<string, string> { ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page) });
    }

    /// <summary>
    /// A second press of Continue makes the browser drop the first answer, with its cookies. The browser has its token since
    /// the page that asks to continue, so the checkout is still its own.
    /// </summary>
    [Fact]
    public async Task AGuestWhoSendsContinueTwice_KeepsTheCheckout()
    {
        // Arrange: a browser whose cookies are the ones that page gave it, and never any later ones.
        var (link, _, _) = await AskTheAssistantAsync(new Request());

        using var browser = CreateBrowserWithoutCookies();
        var (page, cookies) = await OpenPageAsync(browser, link);

        // Act
        using var first = await SendAsync(browser, HttpMethod.Post, link, cookies, page);
        using var second = await SendAsync(browser, HttpMethod.Post, link, cookies, page);
        using var again = await SendAsync(browser, HttpMethod.Get, link, cookies);

        // Assert
        foreach (var answer in new[] { first, second, again })
        {
            Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);

            using var step = await SendAsync(browser, HttpMethod.Get, answer.Headers.Location.ToString(), cookies);

            Assert.Equal(HttpStatusCode.OK, step.StatusCode);
        }
    }

    /// <summary>
    /// The token a browser gets with that page opens nothing until it presses Continue, and nothing of a checkout another
    /// browser took over.
    /// </summary>
    [Fact]
    public async Task TheTokenOfThePageThatAsks_OpensNothingByItself()
    {
        // Arrange: two people open the link.
        var (link, _, _) = await AskTheAssistantAsync(new Request());

        using var browser = CreateBrowserWithoutCookies();
        var (page, cookies) = await OpenPageAsync(browser, link);
        var (othersPage, othersCookies) = await OpenPageAsync(browser, link);
        var step = await _fixture.InTenantAsync(async services => $"/Checkout/{(await FindAsync(services, link)).Session.SessionId}");

        // Act 1: nobody has pressed Continue.
        using var early = await SendAsync(browser, HttpMethod.Get, step, cookies);

        // Assert 1
        Assert.Equal(HttpStatusCode.NotFound, early.StatusCode);
        Assert.Null(await _fixture.InTenantAsync(async services => (await FindAsync(services, link)).Session.GuestTokenHash));

        // Act 2: one does, then the other.
        using var taken = await SendAsync(browser, HttpMethod.Post, link, cookies, page);
        using var refused = await SendAsync(browser, HttpMethod.Post, link, othersCookies, othersPage);
        using var othersStep = await SendAsync(browser, HttpMethod.Get, step, othersCookies);
        using var ownStep = await SendAsync(browser, HttpMethod.Get, taken.Headers.Location.ToString(), cookies);

        // Assert 2
        Assert.Contains(RefusedPage, WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, othersStep.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ownStep.StatusCode);
    }

    private HttpClient CreateBrowserWithoutCookies()
        => new(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { BaseAddress = _fixture.BaseAddress };

    private static async Task<(string Page, string Cookies)> OpenPageAsync(HttpClient browser, string link)
    {
        using var answer = await browser.GetAsync(link, TestContext.Current.CancellationToken);
        var cookies = SetCookieHeaderValue.ParseList(answer.Headers.GetValues("Set-Cookie").ToList());

        return (await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), string.Join("; ", cookies.Select(cookie => $"{cookie.Name}={cookie.Value}")));
    }

    // Sends a request with these cookies; with a page, presses its Continue button.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient browser, HttpMethod method, string path, string cookies, string page = null)
    {
        using var request = new HttpRequestMessage(method, path);

        request.Headers.Add("Cookie", cookies);

        if (page is not null)
        {
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
            });
        }

        return await browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

    // Whose the checkout's order and its store checkout are.
    private Task<Owners> ReadOwnersAsync(string link)
        => _fixture.InTenantAsync(async services =>
        {
            var (_, order, session) = await FindAsync(services, link);

            return new Owners(order.UserId, session.OwnerId);
        });

    private Task ChangeAsync(string link, Action<AgentCheckout, Order, CheckoutSession> change)
        => _fixture.InTenantAsync(async services =>
        {
            var (checkout, order, session) = await FindAsync(services, link);

            change(checkout, order, session);

            await services.GetRequiredService<IAgentCheckoutStore>().UpdateAsync(checkout, TestContext.Current.CancellationToken);
            await services.GetRequiredService<IOrderStore>().UpdateAsync(order, TestContext.Current.CancellationToken);
            await services.GetRequiredService<ICheckoutSessionStore>().SaveAsync(session, TestContext.Current.CancellationToken);
        });

    private static async Task<(AgentCheckout Checkout, Order Order, CheckoutSession Session)> FindAsync(IServiceProvider services, string link)
    {
        var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(ReadCheckoutId(services, link), TestContext.Current.CancellationToken);

        return (
            checkout,
            await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(checkout.CheckoutSessionId, TestContext.Current.CancellationToken));
    }

    // Runs the assistant's checkout tool for a visitor, and returns its link, the cookies its response set and the total.
    private async Task<(string Link, string Cookies, decimal Total)> AskTheAssistantAsync(Request asked)
    {
        using var client = _fixture.CreateClient();
        var productId = asked.ProductId ?? await GuestCheckoutApiTests.FindPurchasableAsync(client);
        var product = await client.GetAsync("products/" + productId);
        var itemId = product.Json["sku"]?.GetValue<string>() is { Length: > 0 } sku ? sku : productId;

        return await _fixture.InTenantAsync(async services =>
        {
            var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

            httpContext.Request.Scheme = _fixture.BaseAddress.Scheme;
            httpContext.Request.Host = new HostString(_fixture.BaseAddress.Authority);
            httpContext.Request.Headers.UserAgent = "Request/1.0";
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");

            if (asked.WithAKey)
            {
                httpContext.User = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = AIApiKeyKind.Server, Roles = ["Staff"] }, ["Staff"]);
            }

            if (asked.ResponseStarted)
            {
                httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
            }

            using var path = asked.FromTheShoppersPage ? AIToolCallPath.Begin(AIToolCallPath.WebMcp) : null;
            await using var scope = asked.InAScopeOfItsOwn ? services.CreateAsyncScope() : default(AsyncServiceScope?);

            var answer = await new StartStoreCheckoutTool().InvokeAsync(new AIFunctionArguments
            {
                Services = scope?.ServiceProvider ?? services,
                ["items"] = JsonSerializer.SerializeToElement(new[] { new { id = itemId, quantity = 1 } }),
            }, TestContext.Current.CancellationToken);

            if (asked.ScopeIsSavedToo)
            {
                await scope.Value.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var checkout = JsonNode.Parse((string)answer);
            var cookies = SetCookieHeaderValue.ParseList(httpContext.Response.Headers.SetCookie.ToArray());

            return (
                new Uri(checkout["checkout_url"].GetValue<string>()).PathAndQuery,
                string.Join("; ", cookies.Select(cookie => $"{cookie.Name}={cookie.Value}")),
                checkout["total"].GetValue<decimal>());
        });
    }

    private static string ReadCheckoutId(IServiceProvider services, string link)
        => services.GetRequiredService<AgentSiteUrls>().ReadHandoffToken(Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..]));

    private Task<HttpClient> CreateBrowserAsync()
        => _fixture.CreateBrowserClientAsync(TestContext.Current.CancellationToken);

    private static Task<string> ReadAsync(HttpClient browser, string link)
        => browser.GetStringAsync(link, TestContext.Current.CancellationToken);

    // Presses the Continue button, and returns the checkout step it opens.
    private static async Task<string> ContinueAsync(HttpClient browser, string link, string page)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        });
        using var answer = await browser.PostAsync(link, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);

        return answer.Headers.Location.ToString();
    }

    private sealed record Owners(string Order, string Session);

    // How the request that runs the assistant differs from a plain anonymous one.
    private sealed class Request
    {
        public bool ResponseStarted { get; init; }

        public bool InAScopeOfItsOwn { get; init; }

        public bool ScopeIsSavedToo { get; init; }

        public bool FromTheShoppersPage { get; init; }

        public bool WithAKey { get; init; }

        // The first product that can be bought now, unless a test needs one in particular.
        public string ProductId { get; init; }
    }

    // As a web server's response once its first bytes are out: its headers can't be changed.
    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public StartedResponseFeature()
        {
            Headers = new HeaderDictionary { IsReadOnly = true };
        }

        public override bool HasStarted => true;
    }
}
