using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using Stripe;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A user has one Stripe customer in test mode and one in live mode: a site that goes live never sends the test one, which
/// live mode doesn't know.
/// </summary>
public sealed class StripeWalletCustomerTests
{
    private readonly StripeHandler _stripe = new();
    private readonly StripeOptions _options = new();
    private readonly User _user = new() { UserId = "user-1", Email = "pat@example.test" };

    [Fact]
    public async Task EnsureCustomerAsync_KeepsOneCustomerPerMode()
    {
        // Act: tested, then live, then tested again.
        var test = await EnsureAsync();
        _options.IsLive = true;
        var liveBefore = await CreateService().GetCustomerIdAsync("user-1");
        var live = await EnsureAsync();
        var liveAgain = await EnsureAsync();
        _options.IsLive = false;
        var testAgain = await EnsureAsync();

        // Assert
        Assert.Null(liveBefore);
        Assert.NotEqual(test, live);
        Assert.Equal(live, liveAgain);
        Assert.Equal(test, testAgain);
        Assert.Equal(2, _stripe.Customers.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnsureCustomerAsync_ReusesACustomerKeptBeforeModes_OnlyWhileStripeKnowsIt(bool known)
    {
        // Arrange
        _user.Properties["StripeWallet"] = new JsonObject { ["CustomerId"] = "cus_earlier" };

        if (known)
        {
            _stripe.Customers["cus_earlier"] = null;
        }

        // Act
        var first = await EnsureAsync();
        var second = await EnsureAsync();

        // Assert
        Assert.Equal(known, first == "cus_earlier");
        Assert.Equal(first, second);
        Assert.Equal(first, await CreateService().GetCustomerIdAsync("user-1"));
    }

    [Fact]
    public async Task EnsureCustomerAsync_ReplacesACustomerDeletedAtStripe()
    {
        // Arrange: the user's customer is deleted in the Stripe dashboard.
        var deleted = await EnsureAsync();
        _stripe.Customers.Clear();
        _stripe.Customers["cus_someone"] = null;

        // Act
        var replacement = await EnsureAsync();
        var again = await EnsureAsync();

        // Assert: the new customer is asked for with a key of its own, or Stripe would answer with the deleted one.
        Assert.NotEqual(deleted, replacement);
        Assert.Equal(replacement, again);
        Assert.Equal(replacement, await CreateService().GetCustomerIdAsync("user-1"));
        Assert.Equal(["wallet_user-1", "wallet_user-1_" + deleted], _stripe.IdempotencyKeys);
    }

    private Task<string> EnsureAsync()
        => CreateService().EnsureCustomerAsync("user-1", "Pat", "pat@example.test");

    private StripeWalletService CreateService()
    {
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.FindByIdAsync("user-1")).ReturnsAsync(_user);
        users.Setup(manager => manager.UpdateAsync(_user)).ReturnsAsync(IdentityResult.Success);

        var options = new Mock<IOptionsMonitor<StripeOptions>>();
        options.Setup(monitor => monitor.CurrentValue).Returns(_options);

        return new StripeWalletService(
            users.Object,
            new StripeClient("sk_test_wallet", httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0)),
            options.Object,
            NullLogger<StripeWalletService>.Instance);
    }

    private sealed class StripeHandler : HttpMessageHandler
    {
        public ConcurrentDictionary<string, string> Customers { get; } = [];

        public ConcurrentQueue<string> IdempotencyKeys { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var id = request.RequestUri.Segments[^1];

            if (request.Method == HttpMethod.Post)
            {
                id = "cus_" + (Customers.Count + 1);
                Customers[id] = null;
                IdempotencyKeys.Enqueue(string.Join(',', request.Headers.GetValues("Idempotency-Key")));
            }

            var found = Customers.ContainsKey(id);
            var body = found
                ? new JsonObject { ["id"] = id, ["object"] = "customer" }
                : new JsonObject { ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["code"] = "resource_missing", ["message"] = "No such customer" } };

            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            });
        }
    }
}
