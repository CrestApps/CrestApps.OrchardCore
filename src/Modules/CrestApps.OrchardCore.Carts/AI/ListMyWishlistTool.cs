using System.Text.Json;
using CrestApps.OrchardCore.Carts.Wishlists;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Carts.AI;

/// <summary>
/// Lists the signed-in shopper's own wishlist as the Wishlist page of their account does
/// (<see cref="WishlistService.GetAsync"/> and <see cref="WishlistService.LoadProductsAsync"/>): the products still for
/// sale, newest saved first, each with its price (<see cref="IProductSnapshotResolver"/>) and, for a product whose stock is
/// counted, its stock (<see cref="IProductAvailabilityProvider"/>, of all its variants on sale together).
/// </summary>
internal sealed class ListMyWishlistTool : WishlistAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyWishlist";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the products saved to your wishlist, newest first, with their price and stock. A product no longer sold drops off the list.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, string userId, CancellationToken cancellationToken)
    {
        var wishlist = await services.GetRequiredService<WishlistService>().GetAsync(userId, cancellationToken);
        var products = await WishlistService.LoadProductsAsync(services.GetRequiredService<IContentManager>(), wishlist);
        var resolver = services.GetService<IProductSnapshotResolver>();
        var availability = services.GetServices<IProductAvailabilityProvider>();
        var items = new List<object>();

        // In the order they were saved, newest first; a product no longer sold drops off, as on the page.
        foreach (var saved in wishlist?.Items ?? [])
        {
            if (!products.TryGetValue(saved.ContentItemId, out var product))
            {
                continue;
            }

            List<ProductVariant> variants = product.TryGet<ProductVariantsPart>(out var variantsPart) && variantsPart.HasVariants
                ? variantsPart.GetAvailable().ToList()
                : [];
            var sellable = resolver is null
                ? null
                : await resolver.ResolveAsync(new ProductSnapshotContext(product) { VariantId = variants.FirstOrDefault()?.VariantId }, cancellationToken);
            var keys = variants.Count > 0
                ? variants.Select(variant => new ProductStockKey(product.ContentItemId, variant.VariantId)).ToArray()
                : [new ProductStockKey(product.ContentItemId, null)];
            var stock = await availability.GetAvailabilityAsync(keys, cancellationToken: cancellationToken);
            var counted = ProductAvailabilityProviderExtensions.Combine(stock.Values);

            items.Add(new
            {
                productId = product.ContentItemId,
                title = product.DisplayText,
                price = sellable?.UnitPrice,
                currency = sellable?.Currency,
                variants = variants.Count > 0 ? variants.Count : (int?)null,
                stock = counted is null ? "notCounted" : ToCamel(counted.Status.ToString()),
                available = counted?.Available,
                canBuy = sellable is not null && (counted is null || counted.CanBuy(1)),
                saved = await LocalTimeAsync(services, saved.AddedUtc),
            });
        }

        return Json(new
        {
            items,
            count = items.Count,
            note = items.Count == 0
                ? "Your wishlist is empty. updateMyWishlist saves a product to it."
                : "Prices are the products' own (for a product with variants, its first variant on sale); the cart prices them again in your currency when you add them.",
        });
    }

    private static string ToCamel(string value)
        => string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
