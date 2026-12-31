using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// An AI agent platform buying over the Agentic Commerce Protocol, end to end, with the test payment provider; and
/// the guarantees that matter most to a buyer: a checkout is paid once, however many times, and however quickly, the
/// agent asks to complete it.
/// </summary>
[Collection(CommerceApiCollection.Name)]
public sealed class AgenticCheckoutTests
{
    private const string ApiVersion = "2026-04-17";

    private static readonly object _address = new
    {
        name = "Agent Buyer",
        line_one = "500 Pine St",
        city = "Seattle",
        state = "WA",
        country = "US",
        postal_code = "98101",
    };

    private readonly CommerceApiFixture _fixture;

    public AgenticCheckoutTests(CommerceApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AnAgent_ChecksOut_AndTheOrderIsPaidOnce()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal(200, completed.Status);
        Assert.Equal("completed", completed.Json["status"].GetValue<string>());
        Assert.NotNull(completed.Json["order"]?["id"]);

        // Completing a completed checkout never pays again.
        var again = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.NotEqual(200, again.Status);

        await AssertPaidOnceAsync(id);
    }

    [Fact]
    public async Task ParallelCompletes_WithDifferentKeys_PayOnce()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"))));

        var completed = answers.Where(answer => answer.Status == 200 && answer.Json?["status"]?.GetValue<string>() == "completed").ToList();

        Assert.True(completed.Count >= 1, string.Join(Environment.NewLine, answers.Select(answer => answer.ToString())));
        Assert.Single(completed.Select(answer => answer.Json["order"]["id"].GetValue<string>()).Distinct());

        await AssertPaidOnceAsync(id);
    }

    [Fact]
    public async Task ParallelCompletes_WithTheSameKey_PayOnce_AndReplayTheAnswer()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        var key = Guid.NewGuid().ToString();

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"), key)));

        // One request runs; the others are told it's still running, or get its answer replayed.
        Assert.All(answers, answer => Assert.True(answer.Status is 200 or 409, answer.ToString()));
        Assert.Contains(answers, answer => answer.Status == 200);

        var replay = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"), key);

        Assert.Equal(200, replay.Status);
        Assert.Equal("completed", replay.Json["status"].GetValue<string>());

        await AssertPaidOnceAsync(id);
    }

    [Fact]
    public async Task ADeclinedPayment_ThenASuccess_PaysOnce()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);

        var declined = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_decline"));

        Assert.NotEqual("completed", declined.Json?["status"]?.GetValue<string>());

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", completed.Json["status"].GetValue<string>());

        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// An order an earlier version stored without a currency gets the one its product is priced in when it's paid, also before
    /// the update reached it.
    /// </summary>
    [Fact]
    public async Task AnOrderWhoseCurrencyIsOnRecord_IsPaid()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        await RemoveCurrencyAsync(id, isOnRecord: true);

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", completed.Json["status"].GetValue<string>());

        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// When the order may be priced in another currency than the store's, no payment begins for it, since its amounts would be
    /// charged as the same number of the store's. The agent gets a new store checkout to pay.
    /// </summary>
    [Fact]
    public async Task AnOrderWithoutACurrency_IsNotCharged()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        await RemoveCurrencyAsync(id);

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.NotEqual("completed", completed.Json?["status"]?.GetValue<string>());

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id);

            Assert.DoesNotContain(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkout.CheckoutSessionId), attempt => attempt.State == PaymentAttemptState.Succeeded);
            Assert.NotEqual(OrderStatus.Paid, (await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId)).Status);
        });

        // The items were priced again, so the agent pays the total it sees now.
        Assert.Contains("The total changed", completed.ToString(), StringComparison.Ordinal);

        var again = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", again.Json["status"].GetValue<string>());

        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// An agent that names a payment handler the store doesn't have is told that, also when the update hasn't reached its order
    /// yet. It keeps its store checkout, and pays that one with the right handler.
    /// </summary>
    [Fact]
    public async Task AWrongPaymentHandler_KeepsTheCheckoutOfAnOrderTheUpdateHasNotReached()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        await RemoveCurrencyAsync(id, isOnRecord: true);
        var before = await GetStoreCheckoutAsync(id);

        var refused = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success", handler: "unknown"));

        Assert.Contains("take payments through that payment handler", refused.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("The total changed", refused.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, await GetStoreCheckoutAsync(id));

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", completed.Json["status"].GetValue<string>());
        Assert.Equal(before, await GetStoreCheckoutAsync(id));

        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// A payment that is at its provider when the store is updated completes its order, which gets the payment's currency.
    /// </summary>
    [Fact]
    public async Task APaymentUnderWay_CompletesAnOrderWithoutACurrency()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);

        await BeginPaymentAsync(id);
        await RemoveCurrencyAsync(id);

        // The next read asks the provider, which took the money meanwhile.
        var read = await agent.GetAsync("checkout_sessions/" + id);

        Assert.Equal("completed", read.Json["status"].GetValue<string>());

        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// Staff can't edit an order while its buyer has a checkout open. Canceling it is their way out: it closes the checkout and
    /// what was listed about the order.
    /// </summary>
    [Fact]
    public async Task CancelingAnOrderWithoutACurrency_ClosesItsCheckout_AndItsIssue()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        await BeginPaymentAsync(id);
        await RemoveCurrencyAsync(id);
        await _fixture.InTenantAsync(async services => await services.GetRequiredService<OrderCurrencyIssues>().ReportUnpayableAsync(
            await services.GetRequiredService<IOrderStore>().FindByIdAsync((await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id)).OrderId)));

        var listed = await FindOrderIssueAsync(id);
        await CancelOrderAsync(id);
        var settled = await FindOrderIssueAsync(id);

        Assert.Equal((PaymentIssueKinds.OrderWithoutCurrency, PaymentIssueStatus.Open), (listed.Kind, listed.Status));
        Assert.Equal((PaymentIssueStatus.Resolved, "The order was canceled."), (settled.Status, settled.ResolutionNote));

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id);

            // The payment the buyer had opened is closed at the provider too.
            Assert.Equal(PaymentAttemptState.Canceled, Assert.Single(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkout.CheckoutSessionId)).State);
            Assert.Equal(CheckoutSessionStatus.Canceled, (await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(checkout.CheckoutSessionId)).Status);
            Assert.Equal(OrderStatus.Canceled, (await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId)).Status);
        });
    }

    /// <summary>
    /// Canceling an order cancels the payment opened for it too. One that goes through in between, once the order is canceled and
    /// before its checkout is, is listed for a refund, also when the order had no currency.
    /// </summary>
    [Fact]
    public async Task APaymentThatArrivesForACanceledOrderWithoutACurrency_IsListedForARefund()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        await BeginPaymentAsync(id);
        await RemoveCurrencyAsync(id);

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id);
            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId);

            Assert.True(await services.GetRequiredService<IOrderService>().CancelAsync(order, OrderCancelReason.CanceledByStore));
        });

        // The next read asks the provider, which took the money.
        await agent.GetAsync("checkout_sessions/" + id);

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id);
            var taken = Assert.Single(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkout.CheckoutSessionId));
            var issues = await services.GetRequiredService<IPaymentIssueStore>().PageAsync(1, 100, PaymentIssueStatus.Open);
            var issue = Assert.Single(issues.Entries, entry => entry.ReferenceId == checkout.CheckoutSessionId);

            Assert.Equal(PaymentAttemptState.Succeeded, taken.State);
            Assert.Equal((PaymentIssueKinds.PaymentNotApplied, taken.ExpectedAmount + taken.ExpectedTaxAmount, taken.Currency), (issue.Kind, issue.Amount, issue.Currency));
            Assert.Equal(OrderStatus.Canceled, (await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId)).Status);
        });
    }

    [Fact]
    public async Task APlatform_NeverSeesAnotherPlatformsCheckout()
    {
        using var owner = await CreatePlatformAsync();
        using var stranger = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(owner);

        Assert.Equal(404, (await stranger.GetAsync("checkout_sessions/" + id)).Status);
        Assert.Equal(404, (await stranger.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"))).Status);
        Assert.Equal(200, (await owner.GetAsync("checkout_sessions/" + id)).Status);
    }

    private static object Payment(string token, string handler = "test")
        => new
        {
            payment_data = new
            {
                handler_id = handler,
                instrument = new
                {
                    type = "card",
                    credential = new { type = "test", token },
                },
            },
        };

    // A checkout with an item, the buyer and a shipping address: everything but the payment.
    private async Task<string> CreateReadyCheckoutAsync(AgentClient agent)
    {
        var itemId = await FindItemIdAsync();
        var created = await agent.SendAsync("checkout_sessions", new
        {
            line_items = new[] { new { id = itemId, quantity = 1 } },
            currency = "usd",
            buyer = new { email = "agent.buyer@example.com", first_name = "Agent", last_name = "Buyer" },
            fulfillment_details = new { name = "Agent Buyer", email = "agent.buyer@example.com", address = _address },
        });

        Assert.True(created.Status == 201 || created.Status == 200, created.ToString());
        Assert.Equal("ready_for_payment", created.Json["status"].GetValue<string>());

        return created.Json["id"].GetValue<string>();
    }

    // Opens a payment at the test provider, as the store's checkout does, without asking yet whether it went through.
    private Task BeginPaymentAsync(string checkoutId)
        => _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId);
            var begun = await services.GetRequiredService<ICheckoutEngine>().BeginPaymentAsync(checkout.CheckoutSessionId, new BeginPaymentOptions { ProviderKey = "test" });

            Assert.True(begun.Succeeded, begun.ErrorMessage);
            Assert.Contains(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkout.CheckoutSessionId), attempt => attempt.State == PaymentAttemptState.Pending);
        });

    // What staff do with Cancel order on the order's page.
    private Task CancelOrderAsync(string checkoutId)
        => _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId);
            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId);
            var result = await services.GetRequiredService<OrderOperationsService>().CancelAsync(order, note: null, refund: false, restock: false, "admin");

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });

    // The issue about the checkout's order, which has the order's id.
    private Task<PaymentIssue> FindOrderIssueAsync(string checkoutId)
        => _fixture.InTenantAsync(async services => await services.GetRequiredService<IPaymentIssueStore>().FindByIdAsync(
            (await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId)).OrderId));

    // Makes the order one for a product priced in euros that is changed since, in a store that sells in dollars.
    private static async Task SellInEurosAsync(IServiceProvider services, Order order)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var product = await contentManager.NewAsync((await contentManager.GetAsync(order.Lines[0].ContentItemId)).ContentType);

        product.DisplayText = "Wool blanket";
        product.Alter<ProductPart>(part =>
        {
            part.Currency = "EUR";
            part.Price = order.Lines[0].UnitPrice;
        });

        // Not published, so the store's lists don't show it to the other tests.
        await contentManager.CreateAsync(product, VersionOptions.Draft);

        order.Lines[0].ContentItemId = product.ContentItemId;
        order.Lines[0].ContentItemVersionId = null;
    }

    private async Task<string> GetStoreCheckoutAsync(string checkoutId)
    {
        string sessionId = null;

        await _fixture.InTenantAsync(async services => sessionId = (await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId)).CheckoutSessionId);

        Assert.NotNull(sessionId);

        return sessionId;
    }

    // Stores the checkout's order the way versions that kept no currency did: with its currency on record, or in doubt.
    private Task RemoveCurrencyAsync(string checkoutId, bool isOnRecord = false)
        => _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId);
            var orders = services.GetRequiredService<IOrderStore>();
            var order = await orders.FindByIdAsync(checkout.OrderId);

            order.Currency = null;

            if (!isOnRecord)
            {
                await SellInEurosAsync(services, order);
            }

            await orders.UpdateAsync(order);
        });

    private async Task AssertPaidOnceAsync(string checkoutId)
    {
        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(checkoutId);

            Assert.NotNull(checkout);
            Assert.Equal(AgentCheckoutStatus.Completed, checkout.Status);

            var attempts = (await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkout.CheckoutSessionId)).ToList();
            var succeeded = attempts.Where(attempt => attempt.State == PaymentAttemptState.Succeeded).ToList();

            Assert.Single(succeeded);
            Assert.DoesNotContain(attempts, attempt => attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending);

            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId);

            Assert.NotNull(order);
            Assert.Equal(order.Total ?? 0m, succeeded[0].ExpectedAmount + succeeded[0].ExpectedTaxAmount);

            // The order is in the currency that was paid; it used to be stored without one.
            Assert.NotNull(order.Currency);
            Assert.Equal(succeeded[0].Currency, order.Currency);
        });
    }

    private async Task<string> FindItemIdAsync()
    {
        using var client = _fixture.CreateClient();
        var productId = await GuestCheckoutApiTests.FindPurchasableAsync(client);
        var product = await client.GetAsync("products/" + productId);

        return product.Json["sku"]?.GetValue<string>() is { Length: > 0 } sku ? sku : productId;
    }

    private async Task<AgentClient> CreatePlatformAsync()
    {
        var apiKey = AgentPlatformApiKeys.Create();

        await _fixture.InTenantAsync(async services =>
        {
            await services.GetRequiredService<IAgentPlatformStore>().CreateAsync(new AgentPlatform
            {
                ItemId = IdGenerator.GenerateId(),
                Name = "Test agent " + Guid.NewGuid().ToString("N")[..6],
                Enabled = true,
                TestMode = true,
                Protocols = [AgenticCommerceConstants.Protocols.Acp],
                ApiKeyHash = AgentPlatformApiKeys.Hash(apiKey),
                ApiKeyHint = AgentPlatformApiKeys.Hint(apiKey),
                CreatedUtc = DateTime.UtcNow,
            });
        });

        return new AgentClient(new HttpClient { BaseAddress = new Uri(_fixture.BaseAddress, "acp/") }, apiKey);
    }

    /// <summary>
    /// An agent platform calling the store's ACP endpoints with its API key.
    /// </summary>
    private sealed class AgentClient : IDisposable
    {
        private readonly HttpClient _http;

        public AgentClient(HttpClient http, string apiKey)
        {
            _http = http;
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            _http.DefaultRequestHeaders.Add("API-Version", ApiVersion);
        }

        public Task<ApiResponse> GetAsync(string path)
            => SendAsync(HttpMethod.Get, path, body: null, idempotencyKey: null);

        public Task<ApiResponse> SendAsync(string path, object body, string idempotencyKey = null)
            => SendAsync(HttpMethod.Post, path, body, idempotencyKey ?? Guid.NewGuid().ToString());

        private async Task<ApiResponse> SendAsync(HttpMethod method, string path, object body, string idempotencyKey)
        {
            using var request = new HttpRequestMessage(method, path);

            if (body is not null)
            {
                request.Content = JsonContent.Create(body);
            }

            if (idempotencyKey is not null)
            {
                request.Headers.Add("Idempotency-Key", idempotencyKey);
            }

            using var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            return new ApiResponse((int)response.StatusCode, string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text), text);
        }

        public void Dispose()
            => _http.Dispose();
    }
}
