using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Acp;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Orders;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using CrestApps.OrchardCore.Core.Throttling;
using Moq;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// RL-3 (review): REST <c>complete</c> is tagged with the strict <c>agent-checkout-complete</c> request group (30 per 5
/// minutes), but MCP and A2A carry every operation on one route tagged with <c>agent-checkout</c> (120 a minute), so an
/// agent could avoid the stricter limit by changing transport. MCP and A2A now count against an attempt policy, per agent
/// platform and network. Round 5 review: a REST completion, which its route's group already limits (and the store can
/// raise under Tools › Rate Limits), is never counted a second time.
/// </summary>
public sealed class AgentCompletionLimitTests
{
    private const string Version = "2026-08-25";
    private const string Network = "203.0.113.7";

    private readonly Mock<IAgentCheckoutService> _checkouts = new();

    [Fact]
    public async Task UcpCompleteOverMcp_AfterA2aUsedTheBudget_IsRefused_BeforeTheCheckoutIsRead()
    {
        // Arrange
        var operations = CreateUcpOperations(out var mapper);

        // The A2A agent completes through CompleteCheckoutAsync, on a route outside the agent-checkout-complete group.
        for (var i = 0; i < 30; i++)
        {
            await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        }

        var httpContext = new DefaultHttpContext();

        CreateRequest(AgenticCommerceConstants.Protocols.Ucp, JsonNode.Parse($$"""
            { "jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": { "name": "complete_checkout", "arguments": { "id": "chk_1", "checkout": {{UcpCheckoutWithPayment}} } } }
            """)).Set(httpContext);

        // Act
        var result = await UcpMcpEndpoints.HandleAsync(httpContext, _checkouts.Object, mapper, operations);

        // Assert
        var body = Assert.IsType<JsonHttpResult<JsonObject>>(result).Value;

        Assert.Equal(-32000, (int)body["error"]["code"]);
        Assert.Contains("Too many checkouts", (string)body["error"]["message"], StringComparison.Ordinal);
        _checkouts.Verify(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), "chk_1", It.IsAny<CancellationToken>()), Times.Exactly(30));
    }

    [Fact]
    public async Task RestCompletes_WhichTheirRoutesGroupLimits_AreNotCountedAgain()
    {
        // Arrange: the REST route is in the agent-checkout-complete group, so Orchard Core's Rate Limits counts it there.
        var operations = CreateUcpOperations(out _);

        // Act
        for (var i = 0; i < 40; i++)
        {
            var request = CreateRequest(AgenticCommerceConstants.Protocols.Ucp);
            request.CompletionLimitedByRoute = true;

            await operations.CompleteCheckoutAsync(request, "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        }

        // Assert: a store that raised the route's limit is not held to a second, hidden one.
        _checkouts.Verify(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), "chk_1", It.IsAny<CancellationToken>()), Times.Exactly(40));
    }

    [Fact]
    public async Task UcpComplete_ForAnotherPlatformOnTheSameNetwork_HasItsOwnBudget()
    {
        // Arrange
        var operations = CreateUcpOperations(out _);

        for (var i = 0; i < 30; i++)
        {
            await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        }

        // Act
        var other = await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp, platformId: "platform-2"), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(StatusCodes.Status429TooManyRequests, other.StatusCode);
    }

    [Fact]
    public void OnlyARouteInTheCompleteGroup_IsLimitedByItsRoute()
    {
        Assert.True(AgentCompletionLimit.IsLimitedByRoute(On(rateLimitsOn: true, new global::OrchardCore.RateLimits.RateLimitGroupAttribute(AgenticCommerceConstants.RateLimitGroups.CheckoutComplete))));
        Assert.False(AgentCompletionLimit.IsLimitedByRoute(On(rateLimitsOn: true, new global::OrchardCore.RateLimits.RateLimitGroupAttribute(AgenticCommerceConstants.RateLimitGroups.Checkout))));
        Assert.False(AgentCompletionLimit.IsLimitedByRoute(new DefaultHttpContext()));
    }

    /// <summary>
    /// Round 6 review (S3): the REST complete routes are tagged with the group whatever the features, but its limit is
    /// registered only with Orchard Core's Rate Limits feature on. With it off, a REST completion skipped the attempt policy
    /// and nothing limited it. Such a completion is counted against the attempt policy now.
    /// </summary>
    [Fact]
    public void ATaggedRoute_WhoseGroupHasNoLimit_IsNotLimitedByItsRoute()
        => Assert.False(AgentCompletionLimit.IsLimitedByRoute(On(rateLimitsOn: false, new global::OrchardCore.RateLimits.RateLimitGroupAttribute(AgenticCommerceConstants.RateLimitGroups.CheckoutComplete))));

    /// <summary>
    /// Round 6 review (S2, and its follow-up): an unregistered UCP platform's id hashes its profile's address, and a new
    /// origin (a wildcard subdomain, another port) costs a caller nothing, so counting by path or origin still gave a fresh
    /// completion budget per address. Every unregistered platform now shares one.
    /// </summary>
    [Fact]
    public async Task UnregisteredPlatformsOfAnyOrigin_ShareOneCompletionBudget()
    {
        // Arrange
        var operations = CreateUcpOperations(out _);

        for (var i = 0; i < 30; i++)
        {
            await operations.CompleteCheckoutAsync(CreateUnregisteredRequest($"https://s{i}.agent.example/p"), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        }

        // Act
        var otherPort = await operations.CompleteCheckoutAsync(CreateUnregisteredRequest("https://agent.example:8443/p"), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        var otherHost = await operations.CompleteCheckoutAsync(CreateUnregisteredRequest("https://other.example/p1"), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        var registered = await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, otherPort.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, otherHost.StatusCode);
        Assert.NotEqual(StatusCodes.Status429TooManyRequests, registered.StatusCode);
    }

    private static AgentRequest CreateUnregisteredRequest(string profileUrl)
    {
        var request = CreateRequest(AgenticCommerceConstants.Protocols.Ucp, platformId: UcpProfileClient.GetUnregisteredPlatformId(profileUrl));
        request.Context.Properties[UcpProfileClient.ProfileUrlProperty] = profileUrl;

        return request;
    }

    // A request on a route with the metadata, with or without the Rate Limits feature's group limits registered.
    private static DefaultHttpContext On(bool rateLimitsOn, params object[] metadata)
    {
        var services = new ServiceCollection();

        if (rateLimitsOn)
        {
            services.Configure<global::OrchardCore.RateLimits.RateLimitsOptions>(options =>
                options.AddClientGroupRateLimit(AgenticCommerceConstants.RateLimitGroups.CheckoutComplete, 30, TimeSpan.FromMinutes(5), networkOnly: true));
        }

        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        httpContext.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));

        return httpContext;
    }

    [Fact]
    public async Task UcpComplete_FromAnotherNetwork_HasItsOwnBudget()
    {
        // Arrange
        var operations = CreateUcpOperations(out _);

        for (var i = 0; i < 30; i++)
        {
            await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);
        }

        // Act
        var other = await operations.CompleteCheckoutAsync(CreateRequest(AgenticCommerceConstants.Protocols.Ucp, address: "198.51.100.9"), "chk_1", JsonNode.Parse(UcpCheckoutWithPayment), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(StatusCodes.Status429TooManyRequests, other.StatusCode);
        _checkouts.Verify(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), "chk_1", It.IsAny<CancellationToken>()), Times.Exactly(31));
    }

    [Fact]
    public async Task AcpComplete_PastTheLimit_IsRefusedWith429_WhicheverBindingCalls()
    {
        // Arrange: ACP's REST route and its MCP tool both complete through AcpCheckoutOperations.
        var limiter = TestAttemptLimiters.Create(CreateOptions());
        var operations = new AcpCheckoutOperations(_checkouts.Object, new AcpCheckoutMapper(_checkouts.Object), limiter);

        _checkouts.Setup(service => service.CompleteAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<string>(), It.IsAny<AgentPayment>(), It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AgentCheckoutResult.Fail(AgentCheckoutFailure.NotFound, "There is no such checkout."));

        for (var i = 0; i < 30; i++)
        {
            await operations.CompleteAsync(CreateRequest(AgenticCommerceConstants.Protocols.Acp), "chk_1", JsonNode.Parse(AcpPayment), TestContext.Current.CancellationToken);
        }

        // Act
        var refused = await operations.CompleteAsync(CreateRequest(AgenticCommerceConstants.Protocols.Acp), "chk_1", JsonNode.Parse(AcpPayment), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, refused.StatusCode);
        _checkouts.Verify(service => service.CompleteAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<string>(), It.IsAny<AgentPayment>(), It.IsAny<AgentCheckoutUpdate>(), It.IsAny<CancellationToken>()), Times.Exactly(30));
    }

    [Fact]
    public void TheKey_IsThePlatform_AndTheNetworkWhenKnown()
    {
        var platform = global::CrestApps.OrchardCore.Core.Throttling.ClientNetworkKey.ForAgentPlatform("platform-1");

        Assert.Equal(platform, AgentCompletionLimit.GetKey(CreateRequest(AgenticCommerceConstants.Protocols.Ucp, address: null)));
        Assert.Equal(platform + "@" + Network, AgentCompletionLimit.GetKey(CreateRequest(AgenticCommerceConstants.Protocols.Ucp)));
    }

    private const string UcpCheckoutWithPayment = """
        { "payment": { "instruments": [ { "handler_id": "card", "type": "card", "credential": { "type": "token", "token": "tok" } } ] } }
        """;

    private const string AcpPayment = """
        { "payment_data": { "handler_id": "card", "token": "tok" } }
        """;

    private UcpOperations CreateUcpOperations(out UcpCheckoutMapper mapper)
    {
        mapper = new UcpCheckoutMapper(_checkouts.Object, []);

        // Nothing to complete: the limit is counted before the checkout is read.
        _checkouts.Setup(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AgentCheckoutResult.Fail(AgentCheckoutFailure.NotFound, "There is no such checkout."));

        return new UcpOperations(
            _checkouts.Object,
            mapper,
            [],
            Mock.Of<IAgentCheckoutStore>(),
            Mock.Of<IOrderStore>(),
            new AgentOrderViewBuilder(Mock.Of<IAgentItemResolver>(), [], [], null),
            TestAttemptLimiters.Create(CreateOptions()));
    }

    private static AttemptLimitOptions CreateOptions()
        => new AttemptLimitOptions().AddPolicy(AgenticCommerceAttemptPolicies.CheckoutComplete, 30, TimeSpan.FromMinutes(5));

    private static AgentRequest CreateRequest(string protocol, JsonNode json = null, string address = Network, string platformId = "platform-1")
    {
        var request = new AgentRequest
        {
            Platform = new AgentPlatform { ItemId = platformId },
            Version = Version,
            Json = json,
            Context = new AgentCheckoutContext
            {
                PlatformId = platformId,
                Protocol = protocol,
                ProtocolVersion = Version,
                ClientAddress = address,
            },
        };

        request.Capabilities[UcpConstants.Capabilities.Checkout] = Version;

        return request;
    }
}
