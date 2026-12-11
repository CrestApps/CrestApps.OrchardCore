using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Shipping.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// The rules of a product's Shipping part, shared by the part's editor (<c>ShippingPartDisplayDriver</c>) and
/// <c>setProductShippingDetails</c>: the weight and size ranges, the shipping classes a product may take, and which
/// variants keep a weight or size of their own.
/// </summary>
internal static class ShippingPartRules
{
    /// <summary>
    /// The most one unit may weigh, in the store's weight unit.
    /// </summary>
    public const decimal MaxWeight = 1_000_000;

    /// <summary>
    /// The longest a side of one unit may be.
    /// </summary>
    public const decimal MaxSize = 100_000;

    /// <summary>
    /// Gets whether a product's weight is allowed: none, or from 0 to <see cref="MaxWeight"/>.
    /// </summary>
    /// <param name="value">The weight.</param>
    public static bool IsWeight(decimal? value)
        => value is null or (>= 0 and <= MaxWeight);

    /// <summary>
    /// Gets whether a product's length, width or height is allowed: none, or from 0 to <see cref="MaxSize"/>.
    /// </summary>
    /// <param name="value">The length, width or height.</param>
    public static bool IsSize(decimal? value)
        => value is null or (>= 0 and <= MaxSize);

    /// <summary>
    /// Gets whether a variant's own weight counts: from 0 to <see cref="MaxWeight"/>.
    /// </summary>
    /// <param name="value">The weight.</param>
    public static bool IsVariantWeight(decimal? value)
        => value is >= 0 and <= MaxWeight;

    /// <summary>
    /// Gets whether a variant's own size counts: its length, width and height are all more than 0 and at most
    /// <see cref="MaxSize"/>.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    public static bool IsVariantSize(decimal? length, decimal? width, decimal? height)
        => length is > 0 and <= MaxSize && width is > 0 and <= MaxSize && height is > 0 and <= MaxSize;

    /// <summary>
    /// Trims a shipping class, or returns <see langword="null"/> for none.
    /// </summary>
    /// <param name="value">The shipping class.</param>
    public static string NormalizeClass(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Finds a shipping class among those the store lists, or the product's current one, which the editor keeps even
    /// when the store no longer lists it. Returns the class as the store writes it, or <see langword="null"/> when it is
    /// not one of them.
    /// </summary>
    /// <param name="value">The shipping class, trimmed.</param>
    /// <param name="listed">The store's shipping classes.</param>
    /// <param name="current">The product's current shipping class.</param>
    public static string FindClass(string value, IEnumerable<string> listed, string current)
    {
        if (value is null)
        {
            return null;
        }

        var match = (listed ?? []).FirstOrDefault(name => string.Equals(name?.Trim(), value, StringComparison.OrdinalIgnoreCase));

        if (match is not null)
        {
            return match.Trim();
        }

        return string.Equals(current, value, StringComparison.OrdinalIgnoreCase) ? current : null;
    }

    /// <summary>
    /// Lists the variants a product has now, with their titles. Only these keep a weight or size of their own.
    /// </summary>
    /// <param name="contentItem">The product.</param>
    public static IReadOnlyList<(string VariantId, string Title)> GetVariants(ContentItem contentItem)
    {
        if (contentItem?.TryGet<ProductVariantsPart>(out var variants) != true || !variants.HasVariants)
        {
            return [];
        }

        var optionNames = variants.Options?.Count > 0 ? variants.Options.Select(option => option.Name).ToArray() : null;

        return [.. variants.Variants
            .Where(variant => !string.IsNullOrEmpty(variant.VariantId))
            .Select(variant => (variant.VariantId, variant.GetTitle(optionNames)))];
    }

    /// <summary>
    /// Gets the size a variant has of its own, or <see langword="null"/>.
    /// </summary>
    /// <param name="part">The Shipping part.</param>
    /// <param name="variantId">The variant's id.</param>
    public static ShippingDimensions GetVariantDimensions(ShippingPart part, string variantId)
        => part?.VariantDimensions?.TryGetValue(variantId, out var dimensions) == true ? dimensions : null;

    /// <summary>
    /// Gets the weight a variant has of its own, or <see langword="null"/>.
    /// </summary>
    /// <param name="part">The Shipping part.</param>
    /// <param name="variantId">The variant's id.</param>
    public static decimal? GetVariantWeight(ShippingPart part, string variantId)
        => part?.VariantWeights?.TryGetValue(variantId, out var weight) == true ? weight : null;
}
