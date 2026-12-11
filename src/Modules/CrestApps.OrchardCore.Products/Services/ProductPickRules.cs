namespace CrestApps.OrchardCore.Products.Services;

/// <summary>
/// How the product pickers of a product's editor store the products chosen, for the grouped products and the upsells
/// and cross-sells: never the product itself, each product once, and at most a set number. The editors
/// (<c>ProductGroupDisplayDriver</c>, <c>ProductRecommendationsDisplayDriver</c>) and the catalog AI tools both use them.
/// </summary>
internal static class ProductPickRules
{
    /// <summary>
    /// The most upsells, or cross-sells, a product has.
    /// </summary>
    public const int MaxRecommendations = 12;

    /// <summary>
    /// Stores the products chosen in a picker: trimmed ids, without the product itself or a blank, each once, and at most
    /// <paramref name="max"/>.
    /// </summary>
    /// <param name="ids">The content item ids chosen.</param>
    /// <param name="self">The product's own content item id.</param>
    /// <param name="max">The most products kept.</param>
    /// <returns>The content item ids to store.</returns>
    public static List<string> Clean(IEnumerable<string> ids, string self, int max)
        => [.. (ids ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id) && id != self)
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(max)];
}
