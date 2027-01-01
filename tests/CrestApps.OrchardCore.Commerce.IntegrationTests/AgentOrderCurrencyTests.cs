using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Orders bought through the store's own assistant and by an outside AI agent, in a store that sells in one currency and whose
/// products leave theirs blank. They were stored without a currency, so <c>¤153</c> was shown to their buyer and to staff.
/// </summary>
public sealed class AgentOrderCurrencyTests : IClassFixture<AgentStoreFixture>
{
    private const string Assistant = "the store's assistant";
    private const string Agent = "an outside agent";

    private readonly AgentStoreFixture _store;

    public AgentOrderCurrencyTests(AgentStoreFixture store)
    {
        _store = store;
    }

    [Theory]
    [InlineData(Assistant)]
    [InlineData(Agent)]
    public async Task ANewOrder_IsInTheStoresCurrency_AndSaysSoEverywhere(string by)
    {
        // Arrange
        using var purchase = await StartAsync(by, await _store.CreateProductAsync());

        Assert.Equal((OrderStatus.AwaitingPayment, "USD"), await ReadOrderAsync(purchase));

        // Act
        await PayAsync(purchase);

        // Assert
        Assert.Equal((OrderStatus.Paid, "USD"), await ReadOrderAsync(purchase));
        await AssertEveryPageShowsAsync(purchase, "$153", "¤");
        Assert.Equal(0, await CountIssuesAsync());
    }

    [Theory]
    [InlineData(Assistant)]
    [InlineData(Agent)]
    public async Task AnOrderPaidBeforeTheUpdate_ShowsTheCurrencyItWasPaidIn(string by)
    {
        // Arrange: as versions that kept no currency stored it.
        using var purchase = await StartAsync(by, await _store.CreateProductAsync());
        await PayAsync(purchase);
        await RemoveCurrencyAsync(purchase);
        Assert.Equal((OrderStatus.Paid, null), await ReadOrderAsync(purchase));

        // Act
        await RunStepAsync();

        // Assert
        Assert.Equal((OrderStatus.Paid, "USD"), await ReadOrderAsync(purchase));
        await AssertEveryPageShowsAsync(purchase, "$153", "¤");
        Assert.Equal(0, await CountIssuesAsync());
    }

    /// <summary>
    /// The rule that holds an order whose currency isn't certain never gets in the way here: a checkout that was running when the
    /// store was updated is paid at the first try, in the same store checkout, whatever happened to its product meanwhile.
    /// </summary>
    [Theory]
    [InlineData(Assistant, "unchanged", false)]
    [InlineData(Assistant, "changed", false)]
    [InlineData(Assistant, "deleted", false)]
    [InlineData(Assistant, "unchanged", true)]
    [InlineData(Assistant, "changed", true)]
    [InlineData(Assistant, "deleted", true)]
    [InlineData(Agent, "unchanged", false)]
    [InlineData(Agent, "changed", false)]
    [InlineData(Agent, "deleted", false)]
    [InlineData(Agent, "unchanged", true)]
    [InlineData(Agent, "changed", true)]
    [InlineData(Agent, "deleted", true)]
    public async Task ACheckoutThatRunsDuringTheUpdate_IsPaidAtTheFirstTry(string by, string product, bool isAfterTheStep)
    {
        // Arrange
        var productId = await _store.CreateProductAsync();
        using var purchase = await StartAsync(by, productId);
        var checkout = await ReadStoreCheckoutAsync(purchase);

        await RemoveCurrencyAsync(purchase);
        await ChangeProductAsync(productId, product);

        if (isAfterTheStep)
        {
            await RunStepAsync();
        }

        // Act
        await PayAsync(purchase);

        // Assert
        Assert.Equal((OrderStatus.Paid, "USD"), await ReadOrderAsync(purchase));
        Assert.Equal(checkout, await ReadStoreCheckoutAsync(purchase));
        Assert.Equal(0, await CountIssuesAsync());
    }

    private Task<Purchase> StartAsync(string by, string productId)
        => by == Assistant ? AskTheAssistantAsync(productId) : SendAnAgentAsync(productId);

    // A signed-in shopper asks the store's assistant, which gives them a link to pay.
    private async Task<Purchase> AskTheAssistantAsync(string productId)
    {
        var userName = "shopper" + Guid.NewGuid().ToString("N")[..8];

        var (checkoutId, link) = await _store.InTenantAsync(async services =>
        {
            var userId = await OrchardTestHost.CreateUserAsync(services, userName);
            var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

            httpContext.Request.Scheme = _store.Host.BaseAddress.Scheme;
            httpContext.Request.Host = new HostString(_store.Host.BaseAddress.Authority);
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userName)], "test"));

            var answer = JsonNode.Parse((string)await new StartStoreCheckoutTool().InvokeAsync(new AIFunctionArguments
            {
                Services = services,
                ["items"] = JsonSerializer.SerializeToElement(new[] { new { id = productId, quantity = 1 } }),
            }, TestContext.Current.CancellationToken));

            Assert.Equal("USD", answer["currency"].GetValue<string>());

            var url = new Uri(answer["checkout_url"].GetValue<string>()).PathAndQuery;

            return (services.GetRequiredService<AgentSiteUrls>().ReadHandoffToken(Uri.UnescapeDataString(url[(url.LastIndexOf('/') + 1)..])), url);
        });

        return new Purchase(checkoutId, userName)
        {
            Shopper = await _store.Host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken),
            Link = link,
        };
    }

    // An agent platform makes a checkout for a buyer who isn't signed in to the store, over the Agentic Commerce Protocol.
    private async Task<Purchase> SendAnAgentAsync(string productId)
    {
        var apiKey = AgentPlatformApiKeys.Create();
        await _store.InTenantAsync(async services =>
        {
            await services.GetRequiredService<IAgentPlatformStore>().CreateAsync(new AgentPlatform
            {
                ItemId = IdGenerator.GenerateId(),
                Name = "Test agent",
                Enabled = true,
                TestMode = true,
                Protocols = [AgenticCommerceConstants.Protocols.Acp],
                ApiKeyHash = AgentPlatformApiKeys.Hash(apiKey),
                ApiKeyHint = AgentPlatformApiKeys.Hint(apiKey),
                CreatedUtc = DateTime.UtcNow,
            }, TestContext.Current.CancellationToken);

            return true;
        });

        var platform = new HttpClient { BaseAddress = new Uri(_store.Host.BaseAddress, "acp/") };
        platform.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        platform.DefaultRequestHeaders.Add("API-Version", AgenticCommerceConstants.Versions.Acp20260417);

        var userName = "buyer" + Guid.NewGuid().ToString("N")[..8];
        var created = await SendAsync(platform, "checkout_sessions", new
        {
            line_items = new[] { new { id = productId, quantity = 1 } },
            currency = "usd",
            buyer = new { email = userName + "@example.com", first_name = "Pat", last_name = "Lee" },
        });

        Assert.Equal("usd", created["currency"].GetValue<string>());

        return new Purchase(created["id"].GetValue<string>(), userName) { Platform = platform };
    }

    private async Task PayAsync(Purchase purchase)
    {
        if (purchase.Platform is not null)
        {
            var completed = await SendAsync(purchase.Platform, $"checkout_sessions/{purchase.CheckoutId}/complete", new
            {
                payment_data = new { handler_id = "test", instrument = new { type = "card", credential = new { type = "test", token = "tok_test_success" } } },
            });

            Assert.True(completed["status"]?.GetValue<string>() == "completed", completed.ToJsonString());

            // The buyer makes an account with the address the agent gave, and opens the link that proves it's theirs. Signing in
            // then brings the order into the account.
            await _store.InTenantAsync(async services =>
            {
                var users = services.GetRequiredService<UserManager<IUser>>();
                var user = (User)await users.FindByIdAsync(await OrchardTestHost.CreateUserAsync(services, purchase.UserName));
                UserEmailOwnership.MarkVerified(user.Properties, user.Email, DateTime.UtcNow);
                Assert.True((await users.UpdateAsync(user)).Succeeded);

                return true;
            });
            purchase.Shopper = await _store.Host.CreateClientAsync(userName: purchase.UserName, cancellationToken: TestContext.Current.CancellationToken);

            return;
        }

        // The shopper follows the assistant's link to their checkout, says who they are, and pays.
        using var opened = await purchase.Shopper.GetAsync(purchase.Link, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);

        var (address, page) = await FollowAsync(purchase.Shopper, opened.Headers.Location);

        Assert.Contains("USD 153.00", page, StringComparison.Ordinal);

        using var contact = await purchase.Shopper.PostAsync(address, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
            ["Contact.Name"] = "Pat Lee",
            ["Contact.Email"] = purchase.UserName + "@example.com",
        }), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, contact.StatusCode);

        var sessionId = await ReadStoreCheckoutAsync(purchase);

        await _store.InTenantAsync(async services =>
        {
            var engine = services.GetRequiredService<ICheckoutEngine>();
            var begun = await engine.BeginPaymentAsync(sessionId, new BeginPaymentOptions { ProviderKey = "test" }, TestContext.Current.CancellationToken);
            Assert.True(begun.Succeeded, begun.ErrorMessage);

            var completed = await engine.TryCompleteAsync(sessionId, TestContext.Current.CancellationToken);
            Assert.True(completed.IsCompleted, completed.ErrorMessage ?? completed.Status.ToString());

            return true;
        });
    }

    // The checkout's address redirects to the step it's at.
    private static async Task<(Uri Address, string Page)> FollowAsync(HttpClient client, Uri address)
    {
        for (var i = 0; i < 5; i++)
        {
            using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

            if (response.StatusCode != HttpStatusCode.Redirect)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);

                return (address, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }

            address = response.Headers.Location;
        }

        throw new InvalidOperationException($"'{address}' keeps redirecting.");
    }

    // My orders and the order's page, as its buyer sees them, and the orders list and the order's page in the admin.
    private async Task AssertEveryPageShowsAsync(Purchase purchase, string amount, string notShown)
    {
        var orderId = (await FindAsync(purchase)).Order.ItemId;
        using var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var (client, path) in new[] { (purchase.Shopper, "account/orders"), (purchase.Shopper, $"account/orders/{orderId}"), (staff, $"Admin/orders/{orderId}") })
        {
            var page = WebUtility.HtmlDecode(await client.GetStringAsync(path, TestContext.Current.CancellationToken));

            Assert.True(page.Contains(amount, StringComparison.Ordinal), $"'{path}' doesn't show {amount}.");
            Assert.False(page.Contains(notShown + "153", StringComparison.Ordinal), $"'{path}' shows {notShown}153.");
        }
    }

    private async Task<string> ReadStoreCheckoutAsync(Purchase purchase)
        => (await FindAsync(purchase)).Checkout.CheckoutSessionId;

    private async Task<(OrderStatus Status, string Currency)> ReadOrderAsync(Purchase purchase)
    {
        var (_, order) = await FindAsync(purchase);

        return (order.Status, order.Currency);
    }

    private Task<(AgentCheckout Checkout, Order Order)> FindAsync(Purchase purchase)
        => _store.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(purchase.CheckoutId, TestContext.Current.CancellationToken);

            return (checkout, await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId, TestContext.Current.CancellationToken));
        });

    // Neither the order, nor its store checkout, nor the agent's checkout kept a currency. The invoice and the payment did.
    private Task<bool> RemoveCurrencyAsync(Purchase purchase)
        => _store.InTenantAsync(async services =>
        {
            var checkouts = services.GetRequiredService<IAgentCheckoutStore>();
            var orders = services.GetRequiredService<IOrderStore>();
            var sessions = services.GetRequiredService<ICheckoutSessionStore>();
            var checkout = await checkouts.FindByIdAsync(purchase.CheckoutId, TestContext.Current.CancellationToken);
            var order = await orders.FindByIdAsync(checkout.OrderId, TestContext.Current.CancellationToken);
            var session = await sessions.GetAsync(checkout.CheckoutSessionId, TestContext.Current.CancellationToken);

            Assert.True(session.TryGet<CheckoutInvoice>(out var invoice));
            Assert.Equal("USD", invoice.Currency);

            checkout.Currency = order.Currency = session.Currency = null;

            await checkouts.UpdateAsync(checkout, TestContext.Current.CancellationToken);
            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
            await sessions.SaveAsync(session, TestContext.Current.CancellationToken);

            return true;
        });

    private Task<bool> ChangeProductAsync(string productId, string change)
        => _store.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            if (change == "changed")
            {
                var product = await contentManager.GetAsync(productId, VersionOptions.DraftRequired);
                product.Alter<ProductPart>(part => part.Price = 160m);
                await contentManager.PublishAsync(product);
            }
            else if (change == "deleted")
            {
                await contentManager.RemoveAsync(await contentManager.GetAsync(productId));
            }

            return true;
        });

    private Task<bool> RunStepAsync()
        => _store.InTenantAsync(services => services.GetServices<IResumableStep>().Single(step => step.Name == "Orders.Currency").RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    private Task<int> CountIssuesAsync()
        => _store.InTenantAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().PageAsync(1, 10, status: null, TestContext.Current.CancellationToken)).Count);

    private static async Task<JsonNode> SendAsync(HttpClient platform, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var response = await platform.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");

        return JsonNode.Parse(text);
    }

    // What was bought, and the browser its buyer is signed in with.
    private sealed class Purchase(string checkoutId, string userName) : IDisposable
    {
        public string CheckoutId { get; } = checkoutId;

        public string UserName { get; } = userName;

        public string Link { get; init; }

        public HttpClient Platform { get; init; }

        public HttpClient Shopper { get; set; }

        public void Dispose()
        {
            Platform?.Dispose();
            Shopper?.Dispose();
        }
    }
}
