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

        var (_, _, visitors) = await AskTheAssistantAsync(new Request());
        var (_, _, keys) = await AskTheAssistantAsync(new Request { WithAKey = true });

        Assert.True(visitors > 0m);
        Assert.Equal(visitors, keys);
    }

    // Runs the assistant's checkout tool for a visitor, and returns its link, the cookies its response set and the total.
    private async Task<(string Link, string Cookies, decimal Total)> AskTheAssistantAsync(Request asked)
    {
        using var client = _fixture.CreateClient();
        var productId = await GuestCheckoutApiTests.FindPurchasableAsync(client);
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

    // How the request that runs the assistant differs from a plain anonymous one.
    private sealed class Request
    {
        public bool ResponseStarted { get; init; }

        public bool InAScopeOfItsOwn { get; init; }

        public bool ScopeIsSavedToo { get; init; }

        public bool FromTheShoppersPage { get; init; }

        public bool WithAKey { get; init; }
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
