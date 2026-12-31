using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.Core.AI.WebMcp.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.WebMcp.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using CheckoutConstants = CrestApps.OrchardCore.Checkout.CheckoutConstants;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// The store's AI tools are marked safe for anonymous storefront visitors, and the cart tools only ever use the cart
/// of the visitor whose request runs them. The tools act for the caller the AI tool caller gives, so a phone customer
/// whose turn a staff member's request started never gets the staff member's cart or checkout.
/// </summary>
public sealed class StoreAIToolsTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Test"));

    private static readonly string[] _storeTools =
    [
        SearchStoreProductsTool.ToolName,
        GetStoreProductTool.ToolName,
        StartStoreCheckoutTool.ToolName,
        AddToStoreCartTool.ToolName,
        GetStoreCartTool.ToolName,
    ];

    [Fact]
    public void ConfigureServices_RegistersTheStoreToolsAsSelectableAndMarksThemAnonymousSafe()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new AIToolsStartup(Mock.Of<IStringLocalizer<AIToolsStartup>>()).ConfigureServices(services);

        // Assert
        var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
        var selectable = tools.GetSelectableTools();

        Assert.All(_storeTools, name =>
        {
            Assert.True(selectable.ContainsKey(name), name);
            Assert.True(tools.IsSafeForVisitors(name), name);
        });
        Assert.Equal(_storeTools.Length, tools.Tools.Keys.Count(tools.IsSafeForVisitors));
    }

    [Fact]
    public async Task GetStoreCart_ReturnsTheCallersOwnCart()
    {
        // Arrange
        var harness = new CartHarness();

        // Act
        var json = await harness.InvokeAsync(new GetStoreCartTool(), new() { ["cartId"] = "someone-elses-cart" });

        // Assert
        var cart = JsonNode.Parse(json);

        Assert.Equal(3, cart["item_count"].GetValue<int>());
        Assert.Equal("USD", cart["currency"].GetValue<string>());
        Assert.Equal(30m, cart["subtotal"].GetValue<decimal>());
        Assert.Equal("item-1", cart["items"][0]["id"].GetValue<string>());
        Assert.Equal("Shirt", cart["items"][0]["title"].GetValue<string>());

        // The tool takes no cart id: it reads the request's cart, and nothing else.
        harness.Carts.Verify(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>()), Times.Once());
        harness.Carts.Verify(carts => carts.PriceAsync(harness.Cart, It.IsAny<CancellationToken>()), Times.Once());
        harness.Carts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetStoreCart_ReturnsAnEmptyCartWhenTheVisitorHasNone()
    {
        // Arrange
        var harness = new CartHarness { HasCart = false };

        // Act
        var json = await harness.InvokeAsync(new GetStoreCartTool());

        // Assert
        var cart = JsonNode.Parse(json);

        Assert.Equal(0, cart["item_count"].GetValue<int>());
        Assert.Empty(cart["items"].AsArray());
    }

    [Fact]
    public async Task CartTools_RefuseToRunOutsideAVisitorsRequest()
    {
        // Arrange
        var harness = new CartHarness { HasRequest = false };

        // Act
        var view = await harness.InvokeAsync(new GetStoreCartTool());
        var add = await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1" });

        // Assert
        Assert.Equal(view, add);
        Assert.DoesNotContain("{", view, StringComparison.Ordinal);
        harness.Carts.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(AIApiKeyKind.Server)]
    [InlineData(AIApiKeyKind.Browser)]
    public async Task CartTools_RefuseACallerWithAKey_WhoseUserEveryVisitorShares(AIApiKeyKind kind)
    {
        // Arrange: a server key has rights of its own, and the site's server still chats with it for all its visitors.
        var harness = new CartHarness { RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = kind, Roles = ["Staff"] }, ["Staff"]) };

        // Act
        var view = await harness.InvokeAsync(new GetStoreCartTool());
        var add = await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1" });

        // Assert
        Assert.Equal(view, add);
        Assert.DoesNotContain("{", view, StringComparison.Ordinal);
        harness.Carts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddToStoreCart_AddsTheResolvedItemToTheCallersOwnCart()
    {
        // Arrange
        var harness = new CartHarness();

        // Act
        var json = await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1", ["quantity"] = 2, ["cartId"] = "someone-elses-cart" });

        // Assert
        var cart = JsonNode.Parse(json);

        Assert.Equal("Shirt was added to your cart.", cart["message"].GetValue<string>());
        Assert.Equal("item-1", cart["items"][0]["id"].GetValue<string>());

        // The cart service finds the caller's cart from the request; the tool only names the item.
        harness.Carts.Verify(carts => carts.AddAsync("product-1", null, "variant-1", 2, It.IsAny<CancellationToken>()), Times.Once());
        harness.Carts.Verify(carts => carts.PriceAsync(harness.Cart, It.IsAny<CancellationToken>()), Times.Once());
        harness.Carts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddToStoreCart_AnswersWhenTheStoreDoesNotSellTheItem()
    {
        // Arrange
        var harness = new CartHarness();

        // Act
        var answer = await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "unknown" });

        // Assert
        Assert.Contains("unknown", answer, StringComparison.Ordinal);
        harness.Carts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddToStoreCart_DoesNotStartAGuestCartItCannotGiveTheGuest()
    {
        // Arrange
        var harness = new CartHarness { HasCart = false, ResponseStarted = true };

        // Act
        await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1" });

        // Assert
        harness.Carts.Verify(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>()), Times.Once());
        harness.Carts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CartTools_RefuseWhenTheCallerIsNotTheRequestsUser()
    {
        // Arrange: a staff member's request runs the turn of a phone customer, a visitor.
        var harness = new CartHarness { RequestUser = _staff, PublishedCaller = new ClaimsPrincipal(new ClaimsIdentity()) };

        // Act
        var view = await harness.InvokeAsync(new GetStoreCartTool());
        var add = await harness.InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1" });

        // Assert
        Assert.DoesNotContain("{", view, StringComparison.Ordinal);
        Assert.DoesNotContain("{", add, StringComparison.Ordinal);
        harness.Carts.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Verifies that the cart tools work over WebMCP, which runs the storefront tools as a visitor whoever is signed in:
    /// the request is the shopper's own page, so the cart is theirs.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CartTools_UseTheShoppersCart_OverWebMcp(bool isSignedIn)
    {
        // Arrange
        var harness = new CartHarness { RequestUser = isSignedIn ? _staff : new ClaimsPrincipal(new ClaimsIdentity()) };
        var service = harness.CreateStorefrontService();

        // Act
        var view = await service.InvokeAsync(GetStoreCartTool.ToolName, null, TestContext.Current.CancellationToken);
        var add = await service.InvokeAsync(AddToStoreCartTool.ToolName, new Dictionary<string, object> { ["id"] = "item-1" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.Succeeded, view.Status);
        Assert.Equal(WebMcpToolInvocationStatus.Succeeded, add.Status);
        harness.Carts.Verify(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce());
        harness.Carts.Verify(carts => carts.AddAsync("product-1", null, "variant-1", 1, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task CartTools_UseTheRequestWhenTheCallerIsTheRequestsUser()
    {
        // Arrange: the chat hub publishes the signed-in user whose request runs the tool.
        var harness = new CartHarness { RequestUser = _staff, PublishedCaller = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Hub")) };

        // Act
        var json = await harness.InvokeAsync(new GetStoreCartTool());

        // Assert
        Assert.Equal(3, JsonNode.Parse(json)["item_count"].GetValue<int>());
    }

    [Fact]
    public async Task StartStoreCheckout_ATurnAStaffMemberStarted_IsNotTheStaffMembersCheckout()
    {
        // Arrange
        var harness = new CartHarness { RequestUser = _staff, PublishedCaller = new ClaimsPrincipal(new ClaimsIdentity()) };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert: nor is it priced for them, and their request is theirs again afterwards.
        Assert.NotNull(harness.CheckoutContext);
        Assert.Null(harness.CheckoutContext.UserId);
        Assert.False(harness.UserAtCheckout.Identity.IsAuthenticated);
        Assert.Same(_staff, harness.HttpContext.User);
    }

    /// <summary>
    /// #1787: a key that acts as a role signs a client in, such as an MCP client, but it is nobody's account. Taken for the
    /// buyer, it owned the checkout, and the hand-off link was refused to every shopper.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_ForAClientWithAKeyThatActsAsARole_HasNoBuyer()
    {
        // Arrange
        var harness = new CartHarness { RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = AIApiKeyKind.Server, Roles = ["Staff"] }, ["Staff"]) };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert: and prices are read as for a visitor, not for the key's role.
        Assert.NotNull(harness.CheckoutContext);
        Assert.Null(harness.CheckoutContext.UserId);
        Assert.False(harness.UserAtCheckout.Identity.IsAuthenticated);
        Assert.Same(harness.RequestUser, harness.HttpContext.User);
    }

    /// <summary>
    /// A client can drop its request while the checkout is made. The server uses a request's context again, so the key's
    /// user must not end up on the next request.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_WhoseRequestEndedMeanwhile_LeavesTheNextRequestAlone()
    {
        // Arrange
        var harness = new CartHarness
        {
            RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = AIApiKeyKind.Server, Roles = ["Staff"] }, ["Staff"]),
            WhileCheckingOut = httpContext =>
            {
                httpContext.Uninitialize();
                httpContext.Initialize(new DefaultHttpContext().Features);
            },
        };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.NotNull(harness.CheckoutContext);
        Assert.False(harness.HttpContext.User.Identity.IsAuthenticated);
    }

    /// <summary>
    /// The page a shopper has open runs a WebMCP call. When they are signed in, the checkout, its order and its prices are
    /// theirs, as in a chat.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_OverWebMcpForASignedInShopper_IsTheirs()
    {
        // Arrange
        var harness = new CartHarness { RequestUser = _staff };
        var service = harness.CreateStorefrontService();

        // Act
        await service.InvokeAsync(StartStoreCheckoutTool.ToolName, new Dictionary<string, object> { ["items"] = new[] { new { id = "item-1" } } }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("staff-1", harness.CheckoutContext.UserId);
        Assert.True(harness.CheckoutContext.IsBuyersBrowser);
        Assert.Same(_staff, harness.UserAtCheckout);
    }

    /// <summary>
    /// A key is nobody's account, whatever it calls the tool through.
    /// </summary>
    [Theory]
    [InlineData(AIApiKeyKind.Server)]
    [InlineData(AIApiKeyKind.Browser)]
    public async Task StartStoreCheckout_OverWebMcpWithAKey_HasNoBuyer(AIApiKeyKind kind)
    {
        // Arrange
        var harness = new CartHarness { RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = kind, Roles = ["Staff"] }, ["Staff"]) };
        var service = harness.CreateStorefrontService();

        // Act
        await service.InvokeAsync(StartStoreCheckoutTool.ToolName, new Dictionary<string, object> { ["items"] = new[] { new { id = "item-1" } } }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(harness.CheckoutContext);
        Assert.Null(harness.CheckoutContext.UserId);
    }

    /// <summary>
    /// A checkout holds stock, so the assistant's count under the same limit as every other checkout start: one network may
    /// start only so many.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_CountsTheShoppersNetwork()
    {
        // Arrange
        var harness = new CartHarness();

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal((CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, "203.0.113.9"), Assert.Single(harness.Attempts));
        Assert.NotNull(harness.CheckoutContext);
    }

    /// <summary>
    /// A key the store gave rights to buys for many shoppers from one address, as an agent platform does, so its shoppers
    /// don't share one network's limit. A browser key is public and acts as a visitor, so it does count.
    /// </summary>
    [Theory]
    [InlineData(AIApiKeyKind.Server, false)]
    [InlineData(AIApiKeyKind.Browser, true)]
    public async Task StartStoreCheckout_WithAKey_CountsTheNetworkOnlyWhenTheKeyIsAVisitors(AIApiKeyKind kind, bool isCounted)
    {
        // Arrange
        var harness = new CartHarness { RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = kind, Roles = ["Staff"] }, ["Staff"]) };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal(isCounted ? ["203.0.113.9"] : [], harness.Attempts.Select(attempt => attempt.Key));
        Assert.NotNull(harness.CheckoutContext);
    }

    /// <summary>
    /// An assistant a customer signs in to with their store account calls from its own address, which all its customers
    /// share, so each counts on their own.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_ForAPersonWhoSignedInToTheirAssistant_CountsThem()
    {
        // Arrange
        var harness = new CartHarness { RequestUser = _staff };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal("user:staff-1", Assert.Single(harness.Attempts).Key);
    }

    /// <summary>
    /// Behind a proxy whose forwarded address no one applied, every visitor has the proxy's address. A browser key's user is
    /// all of its visitors, so nobody is counted there, as no guest is.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_WithABrowserKeyBehindAnUnappliedProxy_CountsNobody()
    {
        // Arrange
        var harness = new CartHarness
        {
            RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = AIApiKeyKind.Browser }, []),
            RequestAddress = "10.0.0.4",
        };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Empty(harness.Attempts);
        Assert.NotNull(harness.CheckoutContext);
    }

    [Fact]
    public async Task StartStoreCheckout_OverTheLimit_StartsNothing()
    {
        // Arrange
        var harness = new CartHarness { IsOverTheLimit = true };

        // Act
        var answer = await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal("Too many checkouts were started. Wait a while and try again.", answer);
        Assert.Null(harness.CheckoutContext);
    }

    /// <summary>
    /// The request that runs a text or phone customer's turn is their provider's, which every such customer shares. Each
    /// conversation counts on its own, or one customer could stop the others.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartStoreCheckout_InATextConversation_CountsTheConversation(bool hasRequest)
    {
        // Arrange
        var harness = new CartHarness { HasRequest = hasRequest };

        using var conversation = AIConversationScope.Begin(new AIConversationContext
        {
            Channel = AIConversationChannels.Sms,
            Session = new AIChatSession { SessionId = "conversation-1" },
        });

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        var (_, key) = Assert.Single(harness.Attempts);
        Assert.Equal(ClientNetworkKey.ForAgentBuyer(AgentCommerceToolBase.AssistantPlatformId, "conversation-1"), key);
    }

    [Fact]
    public async Task StartStoreCheckout_ASignedInCaller_OwnsTheCheckout()
    {
        // Arrange
        var harness = new CartHarness { RequestUser = _staff };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal("staff-1", harness.CheckoutContext.UserId);
        Assert.Same(_staff, harness.UserAtCheckout);
    }

    /// <summary>
    /// #1787: a chat, an MCP client or a text provider only carries the shopper's words, so the checkout the tool starts
    /// isn't given to its request, which would leave the hand-off link refused to the shopper.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_ForAVisitorOutsideTheStoresPages_IsNotFromTheirBrowser()
    {
        // Arrange
        var harness = new CartHarness();

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.NotNull(harness.CheckoutContext);
        Assert.False(harness.CheckoutContext.IsBuyersBrowser);
    }

    /// <summary>
    /// The page the shopper has open runs a WebMCP call, so the checkout is their browser's from the start and the link
    /// never offers it to anyone else.
    /// </summary>
    [Fact]
    public async Task StartStoreCheckout_OverWebMcp_IsFromTheShoppersBrowser()
    {
        // Arrange
        var harness = new CartHarness();
        var service = harness.CreateStorefrontService();

        // Act
        await service.InvokeAsync(StartStoreCheckoutTool.ToolName, new Dictionary<string, object> { ["items"] = new[] { new { id = "item-1" } } }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(harness.CheckoutContext);
        Assert.True(harness.CheckoutContext.IsBuyersBrowser);
        Assert.Null(harness.CheckoutContext.UserId);
    }

    [Theory]
    [InlineData("203.0.113.7", false, false, "203.0.113.7")]
    [InlineData("203.0.113.7", true, false, "203.0.113.7")]
    [InlineData("2001:db8:1:2::7", false, false, "2001:db8:1::/48")]
    [InlineData("10.0.0.4", true, false, "user:staff-1")]
    [InlineData("10.0.0.4", false, false, null)]
    [InlineData(null, false, false, null)]
    [InlineData("203.0.113.7", true, true, null)]
    public async Task StartStoreCheckout_NamesTheShopperItCountsFor(string address, bool isSignedIn, bool isAnotherCaller, string expected)
    {
        // Arrange: a shopper counts by their network, or by their account when every visitor may share it, unless the request
        // is somebody else's.
        var harness = new CartHarness
        {
            RequestUser = isSignedIn ? _staff : new ClaimsPrincipal(new ClaimsIdentity()),
            RequestAddress = address,
            PublishedCaller = isAnotherCaller ? new ClaimsPrincipal(new ClaimsIdentity()) : null,
        };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal(expected is null ? null : "hash of " + expected, harness.CheckoutContext.ClientAddress);
    }

    [Theory]
    [InlineData(AIToolCallPath.Chat, "203.0.113.7")]
    [InlineData(AIToolCallPath.WebMcp, "203.0.113.7")]
    [InlineData(AIToolCallPath.Mcp, null)]
    [InlineData(AIToolCallPath.A2A, null)]
    public async Task StartStoreCheckout_CountsByNetworkOnlyWhereTheShoppersOwnBrowserCalls(string path, string expected)
    {
        // Arrange: another company's AI server calls the MCP server and the A2A host, for many buyers from one address.
        var harness = new CartHarness { RequestAddress = "203.0.113.7" };
        using var callPath = AIToolCallPath.Begin(path);

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal(expected is null ? null : "hash of " + expected, harness.CheckoutContext.ClientAddress);
    }

    [Theory]
    [InlineData(AIApiKeyKind.Browser, "203.0.113.7", "203.0.113.7")]
    [InlineData(AIApiKeyKind.Browser, "10.0.0.4", null)]
    [InlineData(AIApiKeyKind.Server, "203.0.113.7", null)]
    public async Task StartStoreCheckout_CountsVisitorsWithTheSitesBrowserKeyByTheirNetwork(AIApiKeyKind kind, string address, string expected)
    {
        // Arrange: a visitor's browser sends a browser key itself; a server key is sent by a server, for anyone.
        var harness = new CartHarness
        {
            RequestUser = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Kind = kind, AllowedProfileIds = ["profile-1"] }, []),
            RequestAddress = address,
        };

        // Act
        await harness.InvokeAsync(new StartStoreCheckoutTool(), new() { ["items"] = new[] { new { id = "item-1" } } });

        // Assert
        Assert.Equal(expected is null ? null : "hash of " + expected, harness.CheckoutContext.ClientAddress);
    }

    [Theory]
    [InlineData(false, null, false, null, false)]
    [InlineData(true, "user-1", true, "user-1", true)]
    [InlineData(true, "user-1", true, "user-2", false)]
    [InlineData(false, null, true, "user-1", false)]
    [InlineData(true, "user-1", false, null, false)]
    public void IsSameUser_MatchesVisitorsOrTheSameSignedInUser(bool callerSignedIn, string callerId, bool requestSignedIn, string requestId, bool expected)
        => Assert.Equal(expected, AgentCommerceToolBase.IsSameUser(Principal(callerSignedIn, callerId), Principal(requestSignedIn, requestId)));

    [Fact]
    public void IsSameUser_AVisitorIsOnlyTheSamePrincipal()
    {
        // Arrange
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());

        // Act and Assert
        Assert.True(AgentCommerceToolBase.IsSameUser(visitor, visitor));
        Assert.False(AgentCommerceToolBase.IsSameUser(visitor, new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public async Task CartTools_RefuseWhenAVisitorsTurnRunsOnAnotherVisitorsRequest()
    {
        // Arrange: a provider's webhook (a visitor's request) runs the turn of a phone customer, another visitor.
        var harness = new CartHarness { PublishedCaller = new ClaimsPrincipal(new ClaimsIdentity()) };

        // Act
        var view = await harness.InvokeAsync(new GetStoreCartTool());

        // Assert
        Assert.DoesNotContain("{", view, StringComparison.Ordinal);
        harness.Carts.VerifyNoOtherCalls();
    }

    private static ClaimsPrincipal Principal(bool signedIn, string userId)
        => signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());

    private sealed class CartHarness
    {
        public ClaimsPrincipal RequestUser { get; init; } = new(new ClaimsIdentity());

        public ClaimsPrincipal PublishedCaller { get; init; }

        public string RequestAddress { get; init; } = "203.0.113.9";

        public AgentCheckoutContext CheckoutContext { get; private set; }

        public DefaultHttpContext HttpContext { get; private set; }

        public ClaimsPrincipal UserAtCheckout { get; private set; }

        public Action<DefaultHttpContext> WhileCheckingOut { get; init; }

        public bool HasRequest { get; init; } = true;

        public bool HasCart { get; init; } = true;

        public bool ResponseStarted { get; init; }

        public bool IsOverTheLimit { get; init; }

        public List<(string Policy, string Key)> Attempts { get; } = [];

        public Mock<ICartService> Carts { get; } = new();

        public Cart Cart { get; } = new()
        {
            ItemId = "cart-1",
            GuestTokenHash = "visitor-hash",
            Currency = "USD",
            Lines =
            [
                new CartLine { LineId = "line-1", ContentItemId = "product-1", VariantId = "variant-1", Quantity = 3 },
            ],
        };

        public StorefrontWebMcpToolService CreateStorefrontService()
        {
            var collection = CreateServices();
            collection.AddSingleton<IUserAccessor, UserAccessor>();
            collection.AddLogging();
            collection.AddAuthorizationCore();
            collection.AddCoreAITool<GetStoreCartTool>(GetStoreCartTool.ToolName).AnonymousSafe().Selectable();
            collection.AddCoreAITool<AddToStoreCartTool>(AddToStoreCartTool.ToolName).AnonymousSafe().Selectable();
            collection.AddCoreAITool<StartStoreCheckoutTool>(StartStoreCheckoutTool.ToolName).AnonymousSafe().Selectable();

            var services = collection.BuildServiceProvider();

            return new StorefrontWebMcpToolService(
                services,
                services.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
                Mock.Of<IOptionsMonitor<WebMcpOptions>>(monitor => monitor.CurrentValue == new WebMcpOptions { ExposeAllTools = true }),
                NullLogger<StorefrontWebMcpToolService>.Instance);
        }

        public async Task<string> InvokeAsync(AIFunction tool, Dictionary<string, object> arguments = null)
        {
            var collection = CreateServices();

            if (PublishedCaller is not null)
            {
                collection.AddSingleton<IUserAccessor>(provider => new UserAccessor(provider.GetRequiredService<IHttpContextAccessor>()) { User = PublishedCaller });
            }

            var functionArguments = new AIFunctionArguments
            {
                Services = collection.BuildServiceProvider(),
            };

            foreach (var (name, value) in arguments ?? [])
            {
                functionArguments[name] = JsonSerializer.SerializeToElement(value);
            }

            return (string)await tool.InvokeAsync(functionArguments, TestContext.Current.CancellationToken);
        }

        private IServiceCollection CreateServices()
        {
            var httpContext = new DefaultHttpContext
            {
                User = RequestUser,
            };
            httpContext.Connection.RemoteIpAddress = RequestAddress is null ? null : IPAddress.Parse(RequestAddress);

            HttpContext = httpContext;

            if (ResponseStarted)
            {
                httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
            }

            Carts
                .Setup(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(HasCart ? Cart : null);

            Carts
                .Setup(carts => carts.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
                {
                    Cart = cart,
                    Currency = "USD",
                    Lines = [.. cart.Lines.Select(line => new CartLinePricing { Line = line, Title = "Shirt", UnitPrice = 10m, LineTotal = 10m * line.Quantity })],
                });

            Carts
                .Setup(carts => carts.AddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(CartResult.Success(Cart, new LocalizedString("added", "Shirt was added to your cart.")));

            var resolver = new Mock<IAgentItemResolver>();

            resolver
                .Setup(r => r.ResolveAsync("item-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AgentItem("item-1", "product-1", "variant-1"));

            resolver
                .Setup(r => r.GetItemId("product-1", "variant-1", It.IsAny<string>()))
                .Returns("item-1");

            var checkouts = new Mock<IAgentCheckoutService>();

            checkouts
                .Setup(service => service.CreateAsync(It.IsAny<AgentCheckoutContext>(), It.IsAny<AgentCheckoutInput>(), It.IsAny<CancellationToken>()))
                .Callback((AgentCheckoutContext context, AgentCheckoutInput _, CancellationToken _) =>
                {
                    CheckoutContext = context;
                    UserAtCheckout = httpContext.User;
                    WhileCheckingOut?.Invoke(httpContext);
                })
                .ReturnsAsync(AgentCheckoutResult.Fail(AgentCheckoutFailure.NotFound, "stopped"));

            var limiter = new Mock<IAttemptLimiter>();

            limiter
                .Setup(l => l.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((string policy, string key, CancellationToken _) => Attempts.Add((policy, key)))
                .ReturnsAsync(IsOverTheLimit ? new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(5)) : AttemptLimitResult.Unlimited);

            var hasher = new Mock<IKeyedHasher>();

            hasher
                .Setup(value => value.Hash(It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string _, string value) => "hash of " + value);

            return new ServiceCollection()
                .AddSingleton(hasher.Object)
                .AddSingleton(limiter.Object)
                .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = HasRequest ? httpContext : null })
                .AddSingleton(Carts.Object)
                .AddSingleton(resolver.Object)
                .AddSingleton(checkouts.Object);
        }
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
