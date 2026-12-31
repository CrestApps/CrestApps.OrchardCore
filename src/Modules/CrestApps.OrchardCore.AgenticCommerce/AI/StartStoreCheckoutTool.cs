using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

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
        var email = Read(arguments, "email");
        var result = await services.GetRequiredService<IAgentCheckoutService>().CreateAsync(new AgentCheckoutContext
        {
            PlatformId = AssistantPlatformId,
            Protocol = AgenticCommerceConstants.Protocols.Assistant,
            UserId = GetCallerUserId(services),
            ClientAddress = GetShopperHash(services),
        }, new AgentCheckoutInput
        {
            Lines = lines,
            Buyer = email is null ? null : new AgentBuyer { Email = email },
        }, cancellationToken);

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
