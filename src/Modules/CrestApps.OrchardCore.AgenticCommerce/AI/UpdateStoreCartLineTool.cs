using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AgenticCommerce.AI;

/// <summary>
/// Changes how many of a line the visitor who calls it has in their own storefront cart, with the same rules as the
/// cart page's quantity box (<see cref="ICartService.UpdateQuantityAsync"/>): stock, the price's quantity limits and steps;
/// 0 removes the line. It takes no cart id, so it can only change the caller's own cart: a line of another cart is not
/// found. It never checks out or pays.
/// </summary>
public sealed class UpdateStoreCartLineTool : AgentCommerceToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "updateStoreCartLine";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "lineId": { "type": "string", "description": "The cart line's line_id, as getStoreCart returns it." },
            "id": { "type": "string", "description": "Or the item id of the line, when only one line of the cart has it." },
            "quantity": { "type": "integer", "description": "How many the buyer wants, 0 or more; 0 removes the line." }
          },
          "required": ["quantity"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Changes how many of an item the buyer has in their own cart in this store; 0 removes it. Returns the cart.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (!int.TryParse(Read(arguments, "quantity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) || quantity < 0)
        {
            return "Give the quantity the buyer wants: 0 or more, where 0 removes the line.";
        }

        var lineId = Read(arguments, "lineId");
        var id = Read(arguments, "id");

        if (lineId is null && id is null)
        {
            return "Give the line's line_id from getStoreCart.";
        }

        var services = arguments.Services;
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        if (httpContext is null)
        {
            return NoVisitorMessage;
        }

        var carts = services.GetRequiredService<ICartService>();

        // The cart service finds the caller's cart from the request: the signed-in user's, or the guest's from their
        // cart cookie. A line is looked up in that cart only.
        var cart = await carts.GetCurrentAsync(cancellationToken);

        if (cart is not { Lines.Count: > 0 })
        {
            return "The buyer's cart is empty.";
        }

        if (lineId is null)
        {
            var item = await services.GetRequiredService<IAgentItemResolver>().ResolveAsync(id, cancellationToken);
            var matches = cart.Lines
                .Where(line => item is not null && line.ContentItemId == item.ContentItemId && string.Equals(line.VariantId ?? string.Empty, item.VariantId ?? string.Empty, StringComparison.Ordinal))
                .ToList();

            if (matches.Count == 0)
            {
                return $"The buyer's cart has no line with the item id '{id}'. Read it with getStoreCart.";
            }

            if (matches.Count > 1)
            {
                return $"The buyer's cart has {matches.Count} lines with the item id '{id}', such as with other add-ons. Give the line_id from getStoreCart.";
            }

            lineId = matches[0].LineId;
        }
        else if (!cart.Lines.Any(line => line.LineId == lineId))
        {
            return $"The buyer's cart has no line '{lineId}'. Read it with getStoreCart.";
        }

        var result = await carts.UpdateQuantityAsync(lineId, quantity, cancellationToken);

        if (!result.Succeeded)
        {
            return result.Message?.Value ?? "The cart couldn't be changed.";
        }

        var json = await StoreCartJson.WriteAsync(services, httpContext, result.Cart, cancellationToken);

        json["message"] = result.Message?.Value ?? (quantity == 0 ? "The line was removed from the cart." : "The quantity was changed.");

        return json.ToJsonString(JsonOptions);
    }
}
