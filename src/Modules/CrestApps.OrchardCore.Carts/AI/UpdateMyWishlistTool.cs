using System.Text.Json;
using CrestApps.OrchardCore.Carts.Wishlists;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Carts.AI;

/// <summary>
/// Saves a product to the signed-in shopper's own wishlist, or takes one off, as the Save to wishlist button of the
/// product page and the Remove button of the Wishlist page do (<see cref="WishlistService.FindProductAsync"/>, then
/// <see cref="WishlistService.AddAsync"/> or <see cref="WishlistService.RemoveAsync"/>): only a product for sale can be
/// saved, at the top, and a wishlist keeps its newest 100.
/// </summary>
internal sealed class UpdateMyWishlistTool : WishlistAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateMyWishlist";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "action": {
          "type": "string",
          "enum": ["add", "remove"],
          "description": "add saves the product to the wishlist; remove takes it off."
        },
        "productId": {
          "type": "string",
          "description": "The product's content item id, from the store's product search or listMyWishlist."
        }
      },
      "required": ["action", "productId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Saves a product to your wishlist (action add), at the top, or takes one off it (action remove). Only a product for sale can be saved; a wishlist keeps its newest 100 products.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, string userId, CancellationToken cancellationToken)
    {
        var action = ReadString(arguments, "action")?.ToLowerInvariant();

        if (action is not ("add" or "remove"))
        {
            return "Nothing was changed: action must be add or remove.";
        }

        if (ReadString(arguments, "productId") is not { } productId)
        {
            return "Nothing was changed: give the product's id.";
        }

        var wishlists = services.GetRequiredService<WishlistService>();

        if (action == "add")
        {
            if (await WishlistService.FindProductAsync(services.GetRequiredService<IContentManager>(), productId) is not { } product)
            {
                return $"Nothing was saved: no product for sale has the id '{productId}'.";
            }

            await wishlists.AddAsync(userId, product.ContentItemId, cancellationToken);

            if (await CommitAsync(services, cancellationToken) is { } addError)
            {
                return addError;
            }

            return Json(new
            {
                productId = product.ContentItemId,
                title = product.DisplayText,
                saved = true,
                message = $"{product.DisplayText} is saved to your wishlist.",
            });
        }

        if (!await wishlists.ContainsAsync(userId, productId, cancellationToken))
        {
            return $"Nothing was changed: your wishlist has no product with the id '{productId}'. Use listMyWishlist to see it.";
        }

        await wishlists.RemoveAsync(userId, productId, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } removeError)
        {
            return removeError;
        }

        return Json(new
        {
            productId,
            saved = false,
            message = "The product was taken off your wishlist.",
        });
    }
}
