namespace CrestApps.OrchardCore.Markets;

public static class MarketsConstants
{
    public const string Feature = "CrestApps.OrchardCore.Markets";

    /// <summary>
    /// The YesSql collection markets live in.
    /// </summary>
    public const string CollectionName = "Markets";

    /// <summary>
    /// The cookie that keeps the market a shopper picked.
    /// </summary>
    public const string CookieName = "orchard-market";

    /// <summary>
    /// The query string value and request header an app names a market with, by its id or a country code.
    /// </summary>
    public const string QueryName = "market";

    public const string HeaderName = "X-Market";

    /// <summary>
    /// The name of the storefront link that switches the shopper's market, with the <c>marketId</c> and <c>returnUrl</c>
    /// query values.
    /// </summary>
    public const string SwitchRouteName = "MarketSwitch";

    public static class Recipes
    {
        /// <summary>
        /// The recipe step that adds or updates markets.
        /// </summary>
        public const string Markets = "Markets";
    }
}
