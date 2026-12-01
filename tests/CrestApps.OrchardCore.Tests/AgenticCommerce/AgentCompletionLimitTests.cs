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
using Moq;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// RL-3 (review): REST <c>complete</c> is tagged with the strict <c>agent-checkout-complete</c> request group (30 per 5
/// minutes), but MCP and A2A carry every operation on one route tagged with <c>agent-checkout</c> (120 a minute), so an
/// agent could avoid the stricter limit by changing transport. Every binding now counts against one attempt policy.
/// </summary>
public sealed class AgentCompletionLimitTests
{
    private const string Version = "2026-08-25";
    private const string Network = "203.0.113.7";

    private readonly Mock<IAgentCheckoutService> _checkouts = new();

    [Fact]
    public async Task UcpCompleteOverMcp_AfterRestAndA2aUsedTheBudget_IsRefused_BeforeTheCheckoutIsRead()
    {
        // Arrange
        var operations = CreateUcpOperations(out var mapper);

        // The REST route and the A2A agent complete through CompleteCheckoutAsync.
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
    public void ARequestWithNoAddress_CountsAgainstItsPlatform()
    {
        var request = CreateRequest(AgenticCommerceConstants.Protocols.Ucp, address: null);

        Assert.Equal(global::CrestApps.OrchardCore.Core.Throttling.ClientNetworkKey.ForAgentPlatform("platform-1"), AgentCompletionLimit.GetKey(request));
        Assert.Equal(Network, AgentCompletionLimit.GetKey(CreateRequest(AgenticCommerceConstants.Protocols.Ucp)));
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

    private static AgentRequest CreateRequest(string protocol, JsonNode json = null, string address = Network)
    {
        var request = new AgentRequest
        {
            Platform = new AgentPlatform { ItemId = "platform-1" },
            Version = Version,
            Json = json,
            Context = new AgentCheckoutContext
            {
                PlatformId = "platform-1",
                Protocol = protocol,
                ProtocolVersion = Version,
                ClientAddress = address,
            },
        };

        request.Capabilities[UcpConstants.Capabilities.Checkout] = Version;

        return request;
    }
}
