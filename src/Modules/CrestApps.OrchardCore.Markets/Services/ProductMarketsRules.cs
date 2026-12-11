namespace CrestApps.OrchardCore.Markets.Services;

/// <summary>
/// How a product's "Not sold in" markets are stored: only markets that exist, each once. The product editor's card
/// (<c>ProductMarketsDisplayDriver</c>) and <c>setProductMarkets</c> both use it.
/// </summary>
internal static class ProductMarketsRules
{
    /// <summary>
    /// Keeps the market ids chosen that belong to a market, each once, in the order chosen.
    /// </summary>
    /// <param name="ids">The market ids chosen.</param>
    /// <param name="known">The ids of the store's markets.</param>
    /// <returns>The market ids to store.</returns>
    public static List<string> Clean(IEnumerable<string> ids, IReadOnlySet<string> known)
    {
        ArgumentNullException.ThrowIfNull(known);

        return [.. (ids ?? []).Where(known.Contains).Distinct(StringComparer.Ordinal)];
    }
}
