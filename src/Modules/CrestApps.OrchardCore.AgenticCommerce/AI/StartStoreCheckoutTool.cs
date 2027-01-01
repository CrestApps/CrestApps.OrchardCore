using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AgenticCommerce.AI;

/// <summary>
/// Starts a checkout for items the buyer chose with the site's AI assistant, and returns the link the buyer pays at in
/// the store's own checkout. The assistant never pays.
/// </summary>
public sealed class StartStoreCheckoutTool : AgentCommerceToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "startStoreCheckout";

    private const string ShopperHashPurpose = "AgenticCommerce.AssistantShopper";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "items": {
              "type": "array",
              "description": "The items to buy.",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string", "description": "The item id, as searchStoreProducts returns it for a variant." },
                  "quantity": { "type": "integer", "description": "How many. Defaults to 1." }
                },
                "required": ["id"]
              }
            },
            "email": { "type": "string", "description": "The buyer's e-mail address, when they gave it." }
          },
          "required": ["items"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Starts a checkout for the buyer's chosen items and returns its total and the link where the buyer enters their address and pays. Give the buyer the link; never ask for card details.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var lines = new List<AgentCheckoutLineInput>();

        if (arguments.TryGetValue("items", out var value) && JsonSerializer.SerializeToNode(value, JsonOptions) is JsonArray items)
        {
            foreach (var item in items.OfType<JsonObject>())
            {
                lines.Add(new AgentCheckoutLineInput
                {
                    ItemId = AgentJson.String(item, "id"),
                    Quantity = Math.Max(1, AgentJson.Int(item, "quantity") ?? 1),
                });
            }
        }

        if (lines.Count == 0)
        {
            return "Give at least one item id.";
        }

        var services = arguments.Services;

        // The order holds its stock, so a checkout counts under the same limit as every other checkout start.
        if (await services.GetRequiredService<IAttemptLimiter>().AcquireForShopperAsync(CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, GetLimitKey(services), cancellationToken) is { Allowed: false })
        {
            return "Too many checkouts were started. Wait a while and try again.";
        }

        var email = Read(arguments, "email");
        var shopperId = GetCallerUserId(services);
        var context = new AgentCheckoutContext
        {
            PlatformId = AssistantPlatformId,
            Protocol = AgenticCommerceConstants.Protocols.Assistant,
            UserId = shopperId,
            ClientAddress = GetShopperHash(services),
            IsBuyersBrowser = IsShoppersPage,
            OwnsUnitOfWork = RunsInAScopeOfItsOwn(services),
        };
        var input = new AgentCheckoutInput
        {
            Lines = lines,
            Buyer = email is null ? null : new AgentBuyer { Email = email },
        };
        var result = await RunForShopperAsync(services, shopperId, () => services.GetRequiredService<IAgentCheckoutService>().CreateAsync(context, input, cancellationToken));

        if (!result.Succeeded)
        {
            return result.Error;
        }

        var view = result.View;

        return new JsonObject
        {
            ["checkout_url"] = view.ContinueUrl,
            ["currency"] = view.Currency,
            ["total"] = view.Totals.Total,
            ["items"] = new JsonArray([.. view.Lines.Select(line => (JsonNode)new JsonObject { ["title"] = line.Title, ["quantity"] = line.Quantity, ["total"] = line.Total })]),
            ["problems"] = new JsonArray([.. view.Messages.Where(message => message.Type == AgentMessageType.Error && message.Code != AgentMessageCodes.Missing).Select(message => (JsonNode)message.Content)]),
        }.ToJsonString(JsonOptions);
    }

    // The request that runs a text or phone customer's turn is their provider's, which all of them share, so each
    // conversation counts on its own. Only the server opens a conversation. A client the store gave a key with rights, or
    // registered as an OpenID application, buys for many shoppers from one address, so, like an agent platform, only the
    // open checkouts per platform hold it. Anyone else counts by their network. A run with neither a conversation nor a
    // request, such as a chat whose connection closed, counts with all others like it, so closing the connection is no way
    // around the limit.
    private static string GetLimitKey(IServiceProvider services)
    {
        if (AIConversationScope.Current is { } conversation)
        {
            return ClientNetworkKey.ForAgentBuyer(AssistantPlatformId, conversation.Session?.SessionId ?? conversation.ActivityId);
        }

        if (AIToolCallerPrincipal.IsApplication(AIToolCallerPrincipal.GetSignedIn(services)))
        {
            return null;
        }

        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        // Behind a proxy whose forwarded address no one applied, a signed-in shopper counts on their own and a guest isn't
        // counted. A key without rights signs in too, but its user is every visitor who uses it, so it is a guest there.
        if (ClientNetworkKey.IsUnappliedPrivateProxy(httpContext) && AIToolCallerPrincipal.IsApplication(httpContext.User))
        {
            return null;
        }

        // A signed-in customer counts on their own, in the store's chat too: an assistant they signed in to calls from an
        // address its other customers share. Only a call the store's page makes itself (WebMCP) counts by the network, as
        // the cart's checkout does.
        return ClientNetworkKey.ForShopper(httpContext, signedInByUser: !IsShoppersPage && GetCallerUserId(services) is not null);
    }

    // A chat turn, a web request or an MCP client's call saves what its tools did when it ends, and a commit in the middle
    // would detach what it loaded. Nothing saves a plain service scope a caller made for the tool: the checkout service
    // commits the checkout there, or its link would open nothing.
    private static bool RunsInAScopeOfItsOwn(IServiceProvider services)
    {
        return services.GetService<ISession>() is { } session &&
            !ReferenceEquals(session, ShellScope.Services?.GetService<ISession>());
    }

    // Only a keyed hash of who the checkout counts for is kept with it.
    private static string GetShopperHash(IServiceProvider services)
        => GetShopper(services) is { } shopper ? services.GetRequiredService<IKeyedHasher>().Hash(ShopperHashPurpose, shopper) : null;

    // Who the checkout counts for: the shopper's network, signed in or not, as for the cart's own checkout. An IPv6 network is
    // as wide as one site is usually given. The account counts only where every visitor may share the network. Null when the
    // request isn't the shopper's own, such as on a phone call or from another company's AI server, or nobody can be told apart.
    private static string GetShopper(IServiceProvider services)
        => AIToolCallPath.Entry is not (AIToolCallPath.Mcp or AIToolCallPath.A2A) &&
            (GetCallerRequest(services) ?? GetBrowserKeyRequest(services)) is { } request &&
            ClientNetworkKey.SiteOf(ClientNetworkKey.ForShopper(request)) is { } shopper &&
            !string.Equals(shopper, ClientNetworkKey.Unknown, StringComparison.Ordinal)
            ? shopper
            : null;

    // Every visitor sends the same browser key, but each from their own browser, so only the network tells them apart. Any other
    // key is sent by a server.
    private static HttpContext GetBrowserKeyRequest(IServiceProvider services)
        => services.GetService<IHttpContextAccessor>()?.HttpContext is { } request &&
            request.User.HasClaim(claim => claim.Type == AIApiKeys.ProfileClaimType) &&
            !ClientNetworkKey.IsUnappliedPrivateProxy(request) &&
            IsSameUser(AIToolCallerPrincipal.Get(services), request.User)
            ? request
            : null;
}
