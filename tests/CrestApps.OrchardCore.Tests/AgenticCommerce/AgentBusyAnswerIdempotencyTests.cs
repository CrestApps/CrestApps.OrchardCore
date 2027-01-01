using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Acp;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Orders;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Api;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// Issue 1786: UCP and ACP answer a busy checkout with 409 <c>conflict</c> and <c>Retry-After</c>. That answer was kept
/// under the idempotency key for a day or two, so the retry it asks for got the same "busy" back. Both REST bindings run
/// the retry now and keep its answer, so the work is done once; they still keep the 409 of a checkout that can't change any
/// more, which is final. The requests go through each protocol's own endpoint and idempotency policy.
/// </summary>
public sealed class AgentBusyAnswerIdempotencyTests
{
    private const string CheckoutId = "chk_1";
    private const string PlatformId = "platform-1";
    private const string UcpVersion = "2026-08-25";
    private const string Body = """{ "line_items": [ { "id": "mug", "item": { "id": "mug" }, "quantity": 1 } ] }""";

    private readonly Mock<IAgentCheckoutService> _checkouts = new();
    private readonly Mock<IAgentCheckoutStore> _store = new();
    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    public AgentBusyAnswerIdempotencyTests()
    {
        _checkouts
            .Setup(service => service.GetPaymentHandlersAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<AgentCheckoutView>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _checkouts
            .Setup(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Success());
    }

    [Theory]
    [InlineData(AgenticCommerceConstants.Protocols.Ucp)]
    [InlineData(AgenticCommerceConstants.Protocols.Acp)]
    public async Task ABusyUpdate_RetriedWithTheSameKey_Runs(string protocol)
    {
        // Arrange: another request holds the checkout for the first try, and is done by the second.
        _checkouts
            .SetupSequence(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AgentCheckoutResult.Fail(AgentCheckoutFailure.Busy, "Another request is changing this checkout. Try again in a moment."))
            .ReturnsAsync(Success());

        // Act
        var busy = await UpdateAsync(protocol);
        var retried = await UpdateAsync(protocol);
        var again = await UpdateAsync(protocol);

        // Assert: what the agent is told while the checkout is busy is what the protocols promise, as before.
        Assert.Equal(StatusCodes.Status409Conflict, busy.StatusCode);
        Assert.Equal("1", busy.RetryAfter);
        Assert.Equal("conflict", busy.Json["code"].GetValue<string>());
        Assert.Equal(StatusCodes.Status200OK, retried.StatusCode);
        Assert.Equal(CheckoutId, retried.Json["id"].GetValue<string>());

        // The answer that did the work is the one kept: a third send gets it back, and changes nothing.
        Assert.True(JsonNode.DeepEquals(retried.Json, again.Json));
        _checkouts.Verify(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Theory]
    [InlineData(AgenticCommerceConstants.Protocols.Ucp)]
    [InlineData(AgenticCommerceConstants.Protocols.Acp)]
    public async Task AnUpdateOfACheckoutThatCantChange_RetriedWithTheSameKey_GetsTheFirstAnswer(string protocol)
    {
        // Arrange
        _checkouts
            .Setup(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var completed = Success(AgentCheckoutStatus.Completed);

                return AgentCheckoutResult.Fail(AgentCheckoutFailure.InvalidState, "The checkout is completed.", completed.Checkout, completed.View);
            });

        // Act
        var refused = await UpdateAsync(protocol);
        var retried = await UpdateAsync(protocol);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, refused.StatusCode);
        Assert.Empty(refused.RetryAfter);
        Assert.Equal(StatusCodes.Status409Conflict, retried.StatusCode);
        Assert.True(JsonNode.DeepEquals(refused.Json, retried.Json));
        _checkouts.Verify(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AgenticCommerceConstants.Protocols.Ucp, StatusCodes.Status409Conflict)]
    [InlineData(AgenticCommerceConstants.Protocols.Acp, StatusCodes.Status422UnprocessableEntity)]
    public async Task AKeyUsedForAnotherRequest_IsAConflict_AndTheFirstAnswerStaysKept(string protocol, int expectedStatusCode)
    {
        // Arrange
        _checkouts
            .Setup(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Success());

        // Act
        var first = await UpdateAsync(protocol);
        var other = await UpdateAsync(protocol, """{ "line_items": [] }""");
        var retried = await UpdateAsync(protocol);

        // Assert
        Assert.Equal(expectedStatusCode, other.StatusCode);
        Assert.Empty(other.RetryAfter);
        Assert.Equal("idempotency_conflict", other.Json["code"].GetValue<string>());
        Assert.Equal(StatusCodes.Status200OK, retried.StatusCode);
        Assert.True(JsonNode.DeepEquals(first.Json, retried.Json));
        _checkouts.Verify(service => service.UpdateAsync(It.IsAny<AgentCheckoutContext>(), CheckoutId, It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ABusyCart_RetriedWithTheSameKey_IsMadeOnce()
    {
        // Arrange: the platform's allowance is taken for the first try only.
        var free = new Mock<ILocker>();
        var locks = new Mock<IDistributedLock>();

        locks.SetupSequence(value => value.TryAcquireLockAsync("agent-checkout-allowance:" + PlatformId, It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((null, false))
            .ReturnsAsync((free.Object, true));
        _checkouts
            .Setup(service => service.PreviewAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<IList<AgentCheckoutLineInput>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Success().View);

        // Act
        var busy = await CreateCartAsync(locks.Object);

        _store.Verify(store => store.CreateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never);

        var retried = await CreateCartAsync(locks.Object);
        var again = await CreateCartAsync(locks.Object);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, busy.StatusCode);
        Assert.Equal("1", busy.RetryAfter);
        Assert.Equal(StatusCodes.Status201Created, retried.StatusCode);
        Assert.Equal(StatusCodes.Status201Created, again.StatusCode);
        Assert.Equal(retried.Json["id"].GetValue<string>(), again.Json["id"].GetValue<string>());
        _store.Verify(store => store.CreateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AgenticCommerceConstants.Protocols.Ucp)]
    [InlineData(AgenticCommerceConstants.Protocols.Acp)]
    public async Task ACheckoutMadeForAnAgentThatStoppedWaiting_IsWhatTheRetryGets(string protocol)
    {
        // Arrange: a payment handler of the site's own stops when the request is canceled.
        using var agent = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        _checkouts
            .Setup(service => service.CreateAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<AgentCheckoutInput>(), It.IsAny<CancellationToken>()))
            .Callback(agent.Cancel)
            .ReturnsAsync(() => Success());
        _checkouts
            .Setup(service => service.GetPaymentHandlersAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<AgentCheckoutView>(), It.IsAny<CancellationToken>()))
            .Returns((AgentCheckoutContext _, AgentCheckoutView _, CancellationToken token) => token.IsCancellationRequested
                ? Task.FromCanceled<IReadOnlyList<AgentPaymentHandlerDescriptor>>(token)
                : Task.FromResult<IReadOnlyList<AgentPaymentHandlerDescriptor>>([]));

        // Act: nobody reads the first answer.
        await Record.ExceptionAsync(() => CreateAsync(protocol, agent.Token));

        var retried = await CreateAsync(protocol, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(StatusCodes.Status201Created, retried.StatusCode);
        Assert.Equal(CheckoutId, retried.Json["id"].GetValue<string>());
        _checkouts.Verify(service => service.CreateAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<AgentCheckoutInput>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private Task<Answer> CreateAsync(string protocol, CancellationToken requestAborted)
        => protocol == AgenticCommerceConstants.Protocols.Ucp
            ? SendAsync(typeof(UcpEndpoints), "CreateAsync", protocol, UcpEndpoints.Idempotency, HttpMethods.Post, "/ucp/v1/checkout-sessions", Body, requestAborted: requestAborted)
            : SendAsync(typeof(AcpEndpoints), "CreateAsync", protocol, AcpEndpoints.Idempotency, HttpMethods.Post, "/acp/checkout_sessions", Body, requestAborted: requestAborted);

    private Task<Answer> UpdateAsync(string protocol, string body = Body)
        => protocol == AgenticCommerceConstants.Protocols.Ucp
            ? SendAsync(typeof(UcpEndpoints), "UpdateAsync", protocol, UcpEndpoints.Idempotency, HttpMethods.Put, "/ucp/v1/checkout-sessions/" + CheckoutId, body)
            : SendAsync(typeof(AcpEndpoints), "UpdateAsync", protocol, AcpEndpoints.Idempotency, HttpMethods.Post, "/acp/checkout_sessions/" + CheckoutId, body);

    private Task<Answer> CreateCartAsync(IDistributedLock allowanceLock)
        => SendAsync(typeof(UcpCatalogEndpoints), "CreateCartAsync", AgenticCommerceConstants.Protocols.Ucp, UcpEndpoints.Idempotency, HttpMethods.Post, "/ucp/v1/carts", Body, allowanceLock);

    // Sends a request with the same key each time, through the idempotency layer to the endpoint, as routing does.
    private async Task<Answer> SendAsync(
        Type endpoints,
        string name,
        string protocol,
        IdempotencyPolicy policy,
        string method,
        string path,
        string body,
        IDistributedLock allowanceLock = null,
        CancellationToken requestAborted = default)
    {
        var handler = endpoints.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
        var site = new SiteSettings();

        site.Put(new AgenticCommerceSettings { MaxOpenCheckoutsPerPlatform = 5 });

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(_cache)
            .AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance))
            .AddSingleton(_checkouts.Object)
            .AddSingleton(_store.Object)
            .AddSingleton(Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)))
            .AddSingleton(Mock.Of<global::YesSql.ISession>())
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)))
            .AddSingleton(new UcpOperations(_checkouts.Object, new UcpCheckoutMapper(_checkouts.Object, []), [], _store.Object, Mock.Of<IOrderStore>(), new AgentOrderViewBuilder(Mock.Of<IAgentItemResolver>(), [], [], null), TestAttemptLimiters.Allowing()))
            .AddSingleton(new AcpCheckoutOperations(_checkouts.Object, new AcpCheckoutMapper(_checkouts.Object), TestAttemptLimiters.Allowing()))
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "agent-platform:" + PlatformId)], "test")),
            RequestAborted = requestAborted,
        };

        httpContext.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(policy), path));
        httpContext.Request.Method = method;
        httpContext.Request.Path = path;
        httpContext.Request.Headers["Idempotency-Key"] = "key-1";
        httpContext.Response.Body = new MemoryStream();

        CreateRequest(protocol, body).Set(httpContext);

        var result = await new IdempotencyEndpointFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(httpContext), async _ =>
        {
            var arguments = handler.GetParameters()
                .Select(parameter => parameter.ParameterType switch
                {
                    var type when type == typeof(HttpContext) => httpContext,
                    var type when type == typeof(string) => CheckoutId,
                    var type when type == typeof(IDistributedLock) => allowanceLock,
                    var type => services.GetRequiredService(type),
                })
                .ToArray();

            return await (Task<IResult>)handler.Invoke(null, arguments);
        });

        await Assert.IsAssignableFrom<IResult>(result).ExecuteAsync(httpContext);

        httpContext.Response.Body.Position = 0;

        return new Answer(httpContext.Response.StatusCode, httpContext.Response.Headers.RetryAfter.ToString(), await JsonNode.ParseAsync(httpContext.Response.Body, cancellationToken: TestContext.Current.CancellationToken));
    }

    private static AgentRequest CreateRequest(string protocol, string body)
    {
        var version = protocol == AgenticCommerceConstants.Protocols.Ucp ? UcpVersion : "2026-04-17";
        var request = new AgentRequest
        {
            Platform = new AgentPlatform { ItemId = PlatformId },
            Version = version,
            Body = Encoding.UTF8.GetBytes(body),
            Json = JsonNode.Parse(body),
            Context = new AgentCheckoutContext { PlatformId = PlatformId, Protocol = protocol, ProtocolVersion = version },
        };

        request.Capabilities[UcpConstants.Capabilities.Checkout] = version;

        return request;
    }

    private static AgentCheckoutResult Success(AgentCheckoutStatus status = AgentCheckoutStatus.ReadyForComplete)
        => new()
        {
            Checkout = new AgentCheckout { ItemId = CheckoutId, PlatformId = PlatformId, Status = status },
            View = new AgentCheckoutView
            {
                Id = CheckoutId,
                Status = status,
                Currency = "usd",
                Lines = [new AgentCheckoutLineView { Id = "line-1", ItemId = "mug", Title = "Mug", Quantity = 1, UnitPrice = 10m, Subtotal = 10m, Total = 10m }],
                Totals = new AgentCheckoutTotals { Subtotal = 10m, Total = 10m },
            },
        };

    private sealed record Answer(int StatusCode, string RetryAfter, JsonNode Json);
}
