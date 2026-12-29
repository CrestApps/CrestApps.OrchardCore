using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Threading.RateLimiting;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using CrestApps.OrchardCore.Checkout.Api;
using CrestApps.OrchardCore.Checkout.Endpoints;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// RL-0 (SEC-C7): a card tester who starts a new checkout per batch must not get a fresh budget of payment attempts
/// each time, so begin-payment is counted per caller across every checkout. Status polling stays per checkout, so a
/// buyer polling one checkout is not throttled by another.
/// </summary>
public sealed class PaymentThrottleKeyTests
{
    [Fact]
    public void BeginPaymentKey_IsTheSameForEveryCheckoutOfOneCaller()
    {
        // Two requests from one caller, for two checkouts.
        var first = CreateContext("203.0.113.7");
        var second = CreateContext("203.0.113.7");
        first.Request.RouteValues["sessionId"] = "session-a";
        second.Request.RouteValues["sessionId"] = "session-b";

        Assert.Equal(PaymentEndpoints.GetBeginPaymentKey(first), PaymentEndpoints.GetBeginPaymentKey(second));
        Assert.Equal(PaymentEndpoints.GetBeginPaymentKey(first), CheckoutApiEndpoints.GetBeginPaymentKey(second));
    }

    /// <summary>
    /// RL-0 (review): the plan's test. A caller who begins one payment in each of many checkouts is refused once the
    /// per-network budget is spent, by the begin endpoint itself, before any checkout is looked up.
    /// </summary>
    [Fact]
    public async Task BeginningAPaymentInEachOfManyCheckouts_IsRefusedOnceTheNetworksBudgetIsSpent()
    {
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        // No checkout is found, so a begin that gets past the limit answers 404.
        var sessions = Mock.Of<ICheckoutSessionStore>();
        var begin = typeof(PaymentEndpoints).GetMethod("BeginAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var statuses = new List<int>();

        for (var i = 0; i < 31; i++)
        {
            var httpContext = CreateContext("203.0.113.7");
            httpContext.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

            var result = await (Task<IResult>)begin.Invoke(null, ["session-" + i, new PaymentEndpoints.BeginPaymentRequest { ProviderKey = "card" }, httpContext, sessions, Mock.Of<ICheckoutEngine>(), limiter, CancellationToken.None]);

            statuses.Add(((IStatusCodeHttpResult)result).StatusCode ?? 0);
        }

        Assert.All(statuses.Take(30), status => Assert.Equal(StatusCodes.Status404NotFound, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
    }

    /// <summary>
    /// Review 11 (M-payment-status-throttle): the status poll was counted per network and checkout id, before the id
    /// was checked, so each made-up id had a budget of its own. Every poll now counts against the network's budget
    /// ("payment-status-network") whatever id it names, and the per-checkout one counts only the caller's own checkout.
    /// </summary>
    [Fact]
    public async Task PollingTheStatusOfManyMadeUpCheckouts_IsRefusedOnceTheNetworksBudgetIsSpent()
    {
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentStatus, 120, TimeSpan.FromMinutes(5));
        options.AddPolicy("payment-status-network", 600, TimeSpan.FromMinutes(5));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        // No checkout is found, so a poll that gets past the limit answers 404.
        var sessions = Mock.Of<ICheckoutSessionStore>();
        var status = typeof(PaymentEndpoints).GetMethod("StatusAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var statuses = new List<int>();

        for (var i = 0; i < 601; i++)
        {
            var httpContext = CreateContext("203.0.113.7");
            httpContext.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

            var result = await (Task<IResult>)status.Invoke(null, ["made-up-" + i, httpContext, Mock.Of<ICheckoutEngine>(), sessions, limiter, CancellationToken.None]);

            statuses.Add(((IStatusCodeHttpResult)result).StatusCode ?? 0);
        }

        Assert.All(statuses.Take(600), code => Assert.Equal(StatusCodes.Status404NotFound, code));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
    }

    /// <summary>
    /// One holder of an IPv6 /48 has 65,536 /64 networks. Rotating through them gave a fresh per-network budget with each,
    /// so beginning a payment is also counted per site.
    /// </summary>
    [Fact]
    public async Task BeginningPaymentsFromManyNetworksOfOneIPv6Site_IsRefusedOnceTheSitesBudgetIsSpent()
    {
        // Arrange
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginSite, 120, TimeSpan.FromMinutes(10));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        var sessions = Mock.Of<ICheckoutSessionStore>();
        var begin = typeof(PaymentEndpoints).GetMethod("BeginAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var statuses = new List<int>();

        // Act: each begin comes from its own /64 of the same /48.
        for (var i = 0; i < 121; i++)
        {
            var httpContext = CreateContext($"2001:db8:1:{i:x}::1");
            httpContext.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

            var result = await (Task<IResult>)begin.Invoke(null, ["session-" + i, new PaymentEndpoints.BeginPaymentRequest { ProviderKey = "card" }, httpContext, sessions, Mock.Of<ICheckoutEngine>(), limiter, CancellationToken.None]);

            statuses.Add(((IStatusCodeHttpResult)result).StatusCode ?? 0);
        }

        // Assert
        Assert.All(statuses.Take(120), status => Assert.Equal(StatusCodes.Status404NotFound, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
    }

    /// <summary>
    /// Behind a proxy whose forwarded address no one applied every buyer has the proxy's address, so the network's budget
    /// was the whole store's: 30 begins, or 600 status polls, of made-up checkouts stopped every buyer's payment.
    /// </summary>
    [Theory]
    [InlineData("BeginAsync", 30)]
    [InlineData("StatusAsync", 600)]
    public async Task BehindAProxyNoOneApplied_ACheckoutSpendsOnlyItsOwnBudget(string endpoint, int limit)
    {
        // Arrange
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, 120, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentStatusNetwork, 600, TimeSpan.FromMinutes(5));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        var method = typeof(PaymentEndpoints).GetMethod(endpoint, BindingFlags.NonPublic | BindingFlags.Static);
        var sameCheckout = new List<int>();

        // Act
        for (var i = 0; i <= limit; i++)
        {
            sameCheckout.Add(await CallAsync("session-a"));
        }

        var otherCheckout = await CallAsync("session-b");

        // Assert: no checkout is found, so a call that gets past the limit answers 404.
        Assert.All(sameCheckout.Take(limit), status => Assert.Equal(StatusCodes.Status404NotFound, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, sameCheckout[^1]);
        Assert.Equal(StatusCodes.Status404NotFound, otherCheckout);

        async Task<int> CallAsync(string sessionId)
        {
            var httpContext = CreateContext("10.0.0.4");
            httpContext.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

            object[] arguments = endpoint == "BeginAsync"
                ? [sessionId, new PaymentEndpoints.BeginPaymentRequest { ProviderKey = "card" }, httpContext, Mock.Of<ICheckoutSessionStore>(), Mock.Of<ICheckoutEngine>(), limiter, CancellationToken.None]
                : [sessionId, httpContext, Mock.Of<ICheckoutEngine>(), Mock.Of<ICheckoutSessionStore>(), limiter, CancellationToken.None];

            return ((IStatusCodeHttpResult)await (Task<IResult>)method.Invoke(null, arguments)).StatusCode ?? 0;
        }
    }

    /// <summary>
    /// Every begin behind such a proxy counted against one limit for the store, so one visitor could stop everybody's
    /// payments. The endpoints count each checkout by itself; the card-testing gate counts the checkouts that take a card.
    /// </summary>
    [Theory]
    [InlineData(typeof(PaymentEndpoints), "BeginAsync")]
    [InlineData(typeof(CheckoutApiEndpoints), "BeginPaymentAsync")]
    public async Task BehindAProxyNoOneApplied_OneVisitorsCheckoutsDoNotStopAnotherBuyersPayment(Type endpoints, string endpoint)
    {
        // Arrange
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, 120, TimeSpan.FromMinutes(10));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        var store = new Mock<ICheckoutSessionStore>();
        store.Setup(value => value.GetAsync(It.IsAny<string>(), It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutSession());
        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentBeginOutcome { Succeeded = true });
        var method = endpoints.GetMethod(endpoint, BindingFlags.NonPublic | BindingFlags.Static);

        // Act: one visitor begins a payment 31 times in each of five checkouts.
        var last = 0;

        for (var checkout = 0; checkout < 5; checkout++)
        {
            for (var i = 0; i < 31; i++)
            {
                last = await CallAsync("busy-" + checkout);
            }
        }

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, last);
        Assert.Equal(StatusCodes.Status200OK, await CallAsync("another-buyer"));

        async Task<int> CallAsync(string checkoutId)
        {
            var httpContext = CreateContext("10.0.0.4");
            object[] arguments = endpoints == typeof(PaymentEndpoints)
                ? [checkoutId, new PaymentEndpoints.BeginPaymentRequest { ProviderKey = "card" }, httpContext, store.Object, engine.Object, limiter, CancellationToken.None]
                : [checkoutId, new ApiBeginPaymentRequest { PaymentMethod = "card" }, httpContext, store.Object, engine.Object, limiter];
            var task = (Task)method.Invoke(null, arguments);
            await task;
            var result = task.GetType().GetProperty("Result").GetValue(task);

            return ((IStatusCodeHttpResult)(result is INestedHttpResult nested ? nested.Result : result)).StatusCode ?? 0;
        }
    }

    /// <summary>
    /// The Payment Rate Limits feature's limits counted by the proxy's address there, so one visitor could use up everybody's
    /// payments, checkout pages and starts. A guest counts by the checkout, a signed-in buyer by their account.
    /// </summary>
    [Theory]
    [InlineData(CheckoutConstants.RateLimitGroups.Payment, "sessionId", 30)]
    [InlineData(CheckoutConstants.RateLimitGroups.Payment, "id", 30)]
    [InlineData(CheckoutConstants.RateLimitGroups.PaymentStatus, "sessionId", 60)]
    [InlineData(CheckoutConstants.RateLimitGroups.Checkout, "id", 120)]
    public void TheRateLimitGroups_BehindAProxyNoOneApplied_CountEachBuyerByThemselves(string group, string routeValue, int limit)
    {
        // Arrange
        using var limiter = CreateGroupLimiter(group);

        // Act
        var busy = Enumerable.Range(0, limit + 1).Select(_ => Try("10.0.0.4", "busy")).ToArray();

        // Assert
        Assert.All(busy.Take(limit), Assert.True);
        Assert.False(busy[^1]);
        Assert.True(Try("10.0.0.4", "another-buyer"));
        Assert.True(Try("10.0.0.4", "busy", user: "user-1"));

        // Past the proxy that applied the address, a buyer is still counted across checkouts.
        Assert.All(Enumerable.Range(0, limit), i => Assert.True(Try("203.0.113.7", "checkout-" + i)));
        Assert.False(Try("203.0.113.7", "one-more"));

        bool Try(string address, string checkoutId, string user = null)
        {
            var httpContext = CreateContext(address);
            httpContext.Request.RouteValues[routeValue] = checkoutId;
            SignIn(httpContext, user);

            using var lease = limiter.AttemptAcquire(httpContext);

            return lease.IsAcquired;
        }
    }

    [Fact]
    public void StartingACheckout_BehindAProxyNoOneApplied_IsLimitedByAccountOnly()
    {
        // Arrange
        using var limiter = CreateGroupLimiter(CheckoutConstants.RateLimitGroups.Start);

        // Act
        var guests = Enumerable.Range(0, 60).Select(_ => Try("10.0.0.4")).ToArray();
        var customer = Enumerable.Range(0, 31).Select(_ => Try("10.0.0.4", "user-1")).ToArray();
        var direct = Enumerable.Range(0, 31).Select(_ => Try("203.0.113.7")).ToArray();

        // Assert
        Assert.All(guests, Assert.True);
        Assert.All(customer.Take(30), Assert.True);
        Assert.False(customer[^1]);
        Assert.True(Try("10.0.0.4", "user-2"));
        Assert.False(direct[^1]);

        bool Try(string address, string user = null)
        {
            var httpContext = CreateContext(address);
            SignIn(httpContext, user);

            using var lease = limiter.AttemptAcquire(httpContext);

            return lease.IsAcquired;
        }
    }

    private static PartitionedRateLimiter<HttpContext> CreateGroupLimiter(string group)
    {
        var services = new ServiceCollection();
        new PaymentRateLimitsStartup().ConfigureServices(services);
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitsOptions>>().Value;
        var registered = options.GroupRateLimits.Single(limit => limit.GroupName == group);

        return PartitionedRateLimiter.Create<HttpContext, string>(registered.Partitioner);
    }

    private static void SignIn(DefaultHttpContext httpContext, string user)
    {
        if (user is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Name, user)], "Test"));
        }
    }

    [Fact]
    public void StatusKey_StillSeparatesCheckouts()
    {
        var httpContext = CreateContext("203.0.113.7");

        Assert.NotEqual(
            PaymentEndpoints.GetStatusKey(httpContext, "session-a"),
            PaymentEndpoints.GetStatusKey(httpContext, "session-b"));
    }

    [Fact]
    public void BeginPaymentKey_DiffersByCaller()
    {
        Assert.NotEqual(
            PaymentEndpoints.GetBeginPaymentKey(CreateContext("203.0.113.7")),
            PaymentEndpoints.GetBeginPaymentKey(CreateContext("203.0.113.8")));
    }

    private static DefaultHttpContext CreateContext(string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);

        return context;
    }
}
