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
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// An AI agent platform buying over the Agentic Commerce Protocol, end to end, with the test payment provider; and
/// the guarantees that matter most to a buyer: a checkout is paid once, however many times, and however quickly, the
/// agent asks to complete it, and an agent told that a checkout is busy can complete it by asking again, over the
/// Universal Commerce Protocol too.
/// </summary>
[Collection(CommerceApiCollection.Name)]
public sealed partial class AgenticCheckoutTests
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

    /// <summary>
    /// Issue 1786: the 409 that says another request holds the checkout was kept under the idempotency key, so the retry
    /// it asks for got it again for a day (two over UCP), and the checkout could only be paid under a new key.
    /// </summary>
    [Theory]
    [InlineData(AgenticCommerceConstants.Protocols.Acp)]
    [InlineData(AgenticCommerceConstants.Protocols.Ucp)]
    public async Task ABusyComplete_RetriedWithTheSameKey_PaysOnce(string protocol)
    {
        var overUcp = protocol == AgenticCommerceConstants.Protocols.Ucp;

        using var agent = await CreatePlatformAsync(protocol);
        var id = overUcp ? await CreateReadyUcpCheckoutAsync(agent) : await CreateReadyCheckoutAsync(agent);
        var path = (overUcp ? "checkout-sessions/" : "checkout_sessions/") + id + "/complete";
        var payment = overUcp ? UcpPayment("tok_test_success") : Payment("tok_test_success");
        var key = Guid.NewGuid().ToString();
        ApiResponse busy = null;

        // Another request holds the checkout for longer than this one waits for it.
        await _fixture.InTenantAsync(async services =>
        {
            var (locker, locked) = await services.GetRequiredService<IDistributedLock>().TryAcquireLockAsync("agent-checkout:" + id, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2));

            Assert.True(locked);

            await using (locker)
            {
                busy = await agent.SendAsync(path, payment, key);
            }
        });

        Assert.Equal(409, busy.Status);
        Assert.Equal("conflict", busy.Json["code"].GetValue<string>());

        var retried = await agent.SendAsync(path, payment, key);

        Assert.True(retried.Status == 200, retried.ToString());
        Assert.Equal("completed", retried.Json["status"].GetValue<string>());

        // The answer that did the work is kept, so sending it once more gets it back and pays nothing.
        var replayed = await agent.SendAsync(path, payment, key);

        Assert.Equal(200, replayed.Status);
        Assert.True(JsonNode.DeepEquals(retried.Json, replayed.Json), replayed.ToString());

        await AssertPaidOnceAsync(id);

        // A completed checkout can't be completed again, which is final: another key's 409 is kept and comes back whole.
        var finalKey = Guid.NewGuid().ToString();
        var refused = await agent.SendAsync(path, payment, finalKey);
        var refusedAgain = await agent.SendAsync(path, payment, finalKey);

        Assert.Equal(409, refused.Status);
        Assert.Equal(409, refusedAgain.Status);
        Assert.True(JsonNode.DeepEquals(refused.Json, refusedAgain.Json), refusedAgain.ToString());
    }

    /// <summary>
    /// Issue 1786: a new checkout is priced, ordered and its stock held before it is counted against the platform's
    /// allowance, and all of that is let go when the allowance is busy. Its retry must leave one checkout, holding the stock
    /// once.
    /// </summary>
    [Fact]
    public async Task ABusyCreate_RetriedWithTheSameKey_OpensOneCheckout()
    {
        using var acp = await CreatePlatformAsync(AgenticCommerceConstants.Protocols.Acp);
        using var ucp = await CreatePlatformAsync(AgenticCommerceConstants.Protocols.Ucp);
        var sku = await FindStockedItemIdAsync();
        var held = await GetHeldAsync(sku);
        var acpKey = Guid.NewGuid().ToString();
        var ucpKey = Guid.NewGuid().ToString();
        var busy = new List<ApiResponse>();

        // Other requests of both platforms are opening checkouts for longer than these wait for them. The two are sent one
        // after the other, since both take the store's next order number.
        await _fixture.InTenantAsync(async services =>
        {
            var locks = services.GetRequiredService<IDistributedLock>();
            var (acpLocker, acpLocked) = await locks.TryAcquireLockAsync(AgentCheckoutAllowance.GetLockKey(acp.PlatformId), TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2));
            var (ucpLocker, ucpLocked) = await locks.TryAcquireLockAsync(AgentCheckoutAllowance.GetLockKey(ucp.PlatformId), TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2));

            Assert.True(acpLocked && ucpLocked);

            await using (acpLocker)
            await using (ucpLocker)
            {
                busy.Add(await acp.SendAsync("checkout_sessions", NewCheckout(sku), acpKey));
                busy.Add(await ucp.SendAsync("checkout-sessions", NewUcpCheckout(sku), ucpKey));
            }
        });

        Assert.Equal(["409 conflict", "409 conflict"], busy.Select(answer => $"{answer.Status} {answer.Json["code"]}"));
        Assert.Equal(held, await GetHeldAsync(sku));

        foreach (var (agent, path, body, key) in new[]
        {
            (acp, "checkout_sessions", NewCheckout(sku), acpKey),
            (ucp, "checkout-sessions", NewUcpCheckout(sku), ucpKey),
        })
        {
            var made = await agent.SendAsync(path, body, key);
            var again = await agent.SendAsync(path, body, key);

            Assert.True(made.Status == 201, made.ToString());
            Assert.Equal(201, again.Status);
            Assert.Equal(made.Json["id"].GetValue<string>(), again.Json["id"].GetValue<string>());
            Assert.Equal(1, await _fixture.InTenantAsync(services => services.GetRequiredService<IAgentCheckoutStore>().CountOpenAsync(agent.PlatformId)));
        }

        Assert.Equal(held + 2, await GetHeldAsync(sku));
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
    /// Issue 1794: the buyer's payment succeeded and the server stopped before the checkout completed. The agent can't cancel it
    /// then, so nothing is listed for a refund, and the money pays for the order once the checkout completes.
    /// </summary>
    [Fact]
    public async Task AnAgent_CantCancelACheckoutThatTookTheMoney_AndItStillCompletes()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        var checkoutId = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id)).CheckoutSessionId);
        BrokenCheckouts.CantComplete[checkoutId] = true;

        var paid = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));
        Assert.NotEqual("completed", paid.Json?["status"]?.GetValue<string>());

        // Act
        var refused = await agent.SendAsync("checkout_sessions/" + id + "/cancel", body: null);
        var issues = await _fixture.ListIssuesAsync(checkoutId);

        BrokenCheckouts.CantComplete.TryRemove(checkoutId, out _);
        var later = await agent.GetAsync("checkout_sessions/" + id);

        // Assert
        Assert.True(refused.Status is >= 400 and < 500, refused.ToString());
        Assert.Empty(issues);
        Assert.Equal("completed", later.Json["status"].GetValue<string>());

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
    /// The agent stops waiting while its items are priced again. However it asks again, it's told first that the total changed, and
    /// pays once it has seen the new one.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task AnAgentThatStoppedWaiting_IsToldThatTheTotalChanged_WhenItAsksAgain(bool overUcp, bool withTheSameKey)
    {
        // Arrange
        using var agent = await CreatePlatformAsync(overUcp ? AgenticCommerceConstants.Protocols.Ucp : AgenticCommerceConstants.Protocols.Acp);
        var id = overUcp ? await CreateReadyUcpCheckoutAsync(agent) : await CreateReadyCheckoutAsync(agent);
        var path = (overUcp ? "checkout-sessions/" : "checkout_sessions/") + id + "/complete";
        var payment = overUcp ? UcpPayment("tok_test_success") : Payment("tok_test_success");
        await RemoveCurrencyAsync(id);

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.CanceledCheckouts.Once = () =>
        {
            var request = ShellScope.Services.GetRequiredService<IHttpContextAccessor>().HttpContext;
            request.Response.OnCompleted(() =>
            {
                ended.TrySetResult();

                return Task.CompletedTask;
            });
            request.Abort();

            Assert.True(request.RequestAborted.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)));

            return Task.CompletedTask;
        };

        var key = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<HttpRequestException>(() => agent.SendAsync(path, payment, key));
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        // Act
        var again = await agent.SendAsync(path, payment, withTheSameKey ? key : null);
        var paid = await agent.SendAsync(path, payment);

        // Assert
        Assert.Null(_fixture.CanceledCheckouts.Once);
        Assert.NotEqual("completed", again.Json?["status"]?.GetValue<string>());
        Assert.Contains("The total changed", again.ToString(), StringComparison.Ordinal);
        Assert.Equal("completed", paid.Json["status"].GetValue<string>());
        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// The items can't be bought for a moment when they are priced again, so there is no new total yet. The agent is shown it once
    /// there is one, whether it completes or updates the checkout, and pays after that.
    /// </summary>
    [Theory]
    [InlineData("/complete")]
    [InlineData("")]
    public async Task ATotalThatCouldNotBeShown_IsShownBeforeItIsPaid(string request)
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);
        var productId = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().FindByIdAsync(
            (await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(id)).OrderId)).Lines[0].ContentItemId);
        await RemoveCurrencyAsync(id);

        // Act
        ApiResponse closed;
        _fixture.CanceledCheckouts.Once = () => SellAsync(productId, isSold: false);

        try
        {
            closed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));
        }
        finally
        {
            await SellAsync(productId, isSold: true);
        }

        var asked = await agent.SendAsync("checkout_sessions/" + id + request, request.Length == 0 ? new { buyer = new { email = "agent.buyer@example.com", first_name = "Agent", last_name = "Shopper" } } : Payment("tok_test_success"));
        var paid = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        // Assert
        Assert.Equal("not_ready_for_payment", closed.Json["status"].GetValue<string>());
        Assert.Equal("ready_for_payment", asked.Json["status"].GetValue<string>());
        Assert.Contains("The total changed", asked.ToString(), StringComparison.Ordinal);
        Assert.Equal("completed", paid.Json["status"].GetValue<string>());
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

    /// <summary>
    /// Issue 1798: each poll of a checkout tried its wrong discount code again and counted it, so ten polls locked the
    /// buyer out of every code.
    /// </summary>
    [Fact]
    public async Task ACheckoutWithAWrongCode_IsPolledManyTimes_AndTheRightCodeStillWorks()
    {
        using var agent = await CreatePlatformAsync();
        var id = await CreateReadyCheckoutAsync(agent);

        var wrong = await agent.SendAsync("checkout_sessions/" + id, new { discounts = new { codes = new[] { "NOSUCHCODE" } } });

        Assert.Equal(200, wrong.Status);
        Assert.Contains("That code is not recognized.", wrong.Text);

        for (var i = 0; i < 11; i++)
        {
            var polled = await agent.GetAsync("checkout_sessions/" + id);

            Assert.Equal(200, polled.Status);
            Assert.Contains("That code is not recognized.", polled.Text);
        }

        var right = await agent.SendAsync("checkout_sessions/" + id, new { discounts = new { codes = new[] { "WELCOME10" } } });

        Assert.Equal(200, right.Status);
        Assert.DoesNotContain("Too many codes were tried.", right.Text);
        Assert.Contains("WELCOME10", right.Json["discounts"]?["applied"]?.ToJsonString() ?? string.Empty);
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

    private static object UcpPayment(string token)
        => new
        {
            payment = new
            {
                instruments = new[]
                {
                    new
                    {
                        id = "instrument-1",
                        handler_id = "test",
                        type = "card",
                        credential = new { type = "test", token },
                    },
                },
            },
        };

    // The same checkout as CreateReadyCheckoutAsync makes, over UCP.
    private static async Task<string> CreateReadyUcpCheckoutAsync(AgentClient agent)
    {
        var created = await agent.SendAsync("checkout-sessions", NewUcpCheckout());

        Assert.True(created.Status == 201, created.ToString());
        Assert.Equal("ready_for_complete", created.Json["status"].GetValue<string>());

        return created.Json["id"].GetValue<string>();
    }

    private static object NewUcpCheckout(string itemId = CommerceApiFixture.AgentsSku)
        => new
        {
            line_items = new[] { new { item = new { id = itemId }, quantity = 1 } },
            buyer = new { email = "agent.buyer@example.com", first_name = "Agent", last_name = "Buyer" },
            fulfillment = new
            {
                methods = new[]
                {
                    new
                    {
                        type = "shipping",
                        destinations = new[]
                        {
                            new
                            {
                                id = "home",
                                full_name = "Agent Buyer",
                                street_address = "500 Pine St",
                                address_locality = "Seattle",
                                address_region = "WA",
                                address_country = "US",
                                postal_code = "98101",
                            },
                        },
                    },
                },
            },
        };

    // A checkout with an item, the buyer and a shipping address: everything but the payment.
    private static async Task<string> CreateReadyCheckoutAsync(AgentClient agent, string itemId = CommerceApiFixture.AgentsSku)
    {
        var created = await agent.SendAsync("checkout_sessions", NewCheckout(itemId));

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

    private Task SellAsync(string productId, bool isSold)
        => _fixture.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var product = await contentManager.GetAsync(productId, VersionOptions.Latest);

            await (isSold ? contentManager.PublishAsync(product) : contentManager.UnpublishAsync(product));
        });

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

    private static object NewCheckout(string itemId = CommerceApiFixture.AgentsSku)
        => new
        {
            line_items = new[] { new { id = itemId, quantity = 1 } },
            currency = "usd",
            buyer = new { email = "agent.buyer@example.com", first_name = "Agent", last_name = "Buyer" },
            fulfillment_details = new { name = "Agent Buyer", email = "agent.buyer@example.com", address = _address },
        };

    // The units of an item that open checkouts hold.
    private Task<int> GetHeldAsync(string sku)
        => _fixture.InTenantAsync(async services =>
        {
            var item = await services.GetRequiredService<IStockItemStore>().FindBySkuAsync(sku);

            Assert.NotNull(item);

            return item.Reserved;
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

    // The store has few pieces of it, so only a test that counts stock buys it. The others buy what never sells out.
    private async Task<string> FindStockedItemIdAsync()
    {
        using var client = _fixture.CreateClient();
        var productId = await GuestCheckoutApiTests.FindPurchasableAsync(client);
        var product = await client.GetAsync("products/" + productId);

        return product.Json["sku"]?.GetValue<string>() is { Length: > 0 } sku ? sku : productId;
    }

    private async Task<AgentClient> CreatePlatformAsync(string protocol = AgenticCommerceConstants.Protocols.Acp)
    {
        var apiKey = AgentPlatformApiKeys.Create();
        var platformId = IdGenerator.GenerateId();

        await _fixture.InTenantAsync(async services =>
        {
            await services.GetRequiredService<IAgentPlatformStore>().CreateAsync(new AgentPlatform
            {
                ItemId = platformId,
                Name = "Test agent " + Guid.NewGuid().ToString("N")[..6],
                Enabled = true,
                TestMode = true,
                Protocols = [protocol],
                ApiKeyHash = AgentPlatformApiKeys.Hash(apiKey),
                ApiKeyHint = AgentPlatformApiKeys.Hint(apiKey),
                CreatedUtc = DateTime.UtcNow,
            });
        });

        var prefix = protocol == AgenticCommerceConstants.Protocols.Ucp ? "ucp/v1/" : "acp/";

        return new AgentClient(new HttpClient { BaseAddress = new Uri(_fixture.BaseAddress, prefix) }, apiKey, platformId);
    }

    /// <summary>
    /// An agent platform calling the store's ACP or UCP endpoints with its API key.
    /// </summary>
    private sealed class AgentClient : IDisposable
    {
        private readonly HttpClient _http;

        public AgentClient(HttpClient http, string apiKey, string platformId)
        {
            _http = http;
            PlatformId = platformId;
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            _http.DefaultRequestHeaders.Add("API-Version", ApiVersion);
        }

        public string PlatformId { get; }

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
