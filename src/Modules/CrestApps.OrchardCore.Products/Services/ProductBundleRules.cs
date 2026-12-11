using CrestApps.OrchardCore.Products.Core.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Products.Services;

/// <summary>
/// The bundle editor's rules for the products a bundle holds, and how it stores them: each product from 1 to
/// <see cref="MaxQuantity"/> times, never the bundle itself, the same product twice as one row, at most
/// <see cref="ProductBundlePart.MaxItems"/> products, none sold in variants and none a bundle itself. The bundle editor
/// (<c>ProductBundleDisplayDriver</c>) and <c>setProductBundleItems</c> both use them.
/// </summary>
internal static class ProductBundleRules
{
    /// <summary>
    /// The most units of one product a bundle holds.
    /// </summary>
    public const int MaxQuantity = 100;

    /// <summary>
    /// Picks the products of a bundle from the rows chosen: a row without a quantity holds one, the bundle itself and a
    /// quantity out of range are left out (and reported), and the same product twice becomes one row with both quantities.
    /// </summary>
    /// <param name="self">The bundle's own content item id.</param>
    /// <param name="rows">The chosen products and how many of each.</param>
    /// <returns>The products picked, and what was wrong with the rows.</returns>
    public static ProductBundleSelection Select(string self, IEnumerable<(string ContentItemId, int? Quantity)> rows)
    {
        var chosen = (rows ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.ContentItemId))
            .Select(row => (row.ContentItemId, Quantity: row.Quantity ?? 1))
            .ToList();

        var picked = chosen
            .Where(row => row.ContentItemId != self && row.Quantity is > 0 and <= MaxQuantity)
            .GroupBy(row => row.ContentItemId.Trim(), StringComparer.Ordinal)
            .Select(group => (Id: group.Key, Quantity: Math.Min(MaxQuantity, group.Sum(row => row.Quantity))))
            .Take(ProductBundlePart.MaxItems)
            .ToList();

        return new ProductBundleSelection(
            picked,
            chosen.Exists(row => row.Quantity is not (> 0 and <= MaxQuantity)),
            chosen.Exists(row => row.ContentItemId == self));
    }

    /// <summary>
    /// Finds a chosen product sold in variants: a bundle can't say which variant it holds.
    /// </summary>
    /// <param name="products">The chosen products.</param>
    /// <returns>The first product sold in variants, or <see langword="null"/>.</returns>
    public static ContentItem FindSoldInVariants(IEnumerable<ContentItem> products)
        => (products ?? []).FirstOrDefault(item => item.TryGet<ProductVariantsPart>(out var variants) && variants.HasVariants);

    /// <summary>
    /// Finds a chosen product that is a bundle itself: a bundle is made of single products.
    /// </summary>
    /// <param name="products">The chosen products.</param>
    /// <returns>The first bundle, or <see langword="null"/>.</returns>
    public static ContentItem FindBundle(IEnumerable<ContentItem> products)
        => (products ?? []).FirstOrDefault(item => item.TryGet<ProductBundlePart>(out var inner) && inner.Items is { Count: > 0 });

    /// <summary>
    /// Makes the bundle's stored rows from the products picked, leaving out a product that no longer exists.
    /// </summary>
    /// <param name="picked">The products picked.</param>
    /// <param name="products">The chosen products that exist, by content item id.</param>
    /// <returns>The bundle's rows.</returns>
    public static List<ProductBundleItem> ToItems(IEnumerable<(string Id, int Quantity)> picked, IReadOnlyDictionary<string, ContentItem> products)
        => [.. (picked ?? [])
            .Where(item => products.ContainsKey(item.Id))
            .Select(item => new ProductBundleItem { ContentItemId = item.Id, Title = products[item.Id].DisplayText, Quantity = item.Quantity })];
}

/// <summary>
/// The products picked for a bundle, and what was wrong with the rows they were picked from.
/// </summary>
/// <param name="Items">The products picked, by content item id, with how many of each.</param>
/// <param name="QuantityOutOfRange">Whether a row's quantity was not from 1 to <see cref="ProductBundleRules.MaxQuantity"/>.</param>
/// <param name="HoldsItself">Whether a row was the bundle itself.</param>
internal sealed record ProductBundleSelection(IReadOnlyList<(string Id, int Quantity)> Items, bool QuantityOutOfRange, bool HoldsItself);
