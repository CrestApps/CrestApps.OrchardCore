using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Services;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The currencies a purchase order's costs can be in, and the one a new order starts with.
/// </summary>
public sealed class PurchaseOrderCurrencies
{
    private readonly IProductCurrencyProvider _currencies;
    private readonly IShopperCurrency _shopperCurrency;
    private readonly ProductAttributeCatalog _productTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderCurrencies"/> class.
    /// </summary>
    /// <param name="currencies">The store's currencies.</param>
    /// <param name="shopperCurrency">Knows the store's own currency, on a store that sells in several.</param>
    /// <param name="productTypes">The product types, whose settings name the currency of their prices.</param>
    public PurchaseOrderCurrencies(
        IProductCurrencyProvider currencies,
        IShopperCurrency shopperCurrency,
        ProductAttributeCatalog productTypes)
    {
        _currencies = currencies;
        _shopperCurrency = shopperCurrency;
        _productTypes = productTypes;
    }

    /// <summary>
    /// Lists the currencies the store knows.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The currencies, by name.</returns>
    public async Task<IReadOnlyList<CurrencyDefinition>> GetCurrenciesAsync(CancellationToken cancellationToken = default)
        => await _currencies.GetCurrenciesAsync(cancellationToken);

    /// <summary>
    /// Chooses the currency of a new order: the store's own, else the one most product types are priced in, else the
    /// first of the list.
    /// </summary>
    /// <param name="currencies">The currencies from <see cref="GetCurrenciesAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The currency code, or <see langword="null"/> when the store has no currencies.</returns>
    public async Task<string> GetDefaultAsync(IReadOnlyList<CurrencyDefinition> currencies, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currencies);

        if (Find(await _shopperCurrency.GetStoreCurrencyAsync(cancellationToken)) is { } own)
        {
            return own;
        }

        var ofProducts = (await _productTypes.GetProductTypesAsync())
            .Select(type => Find(ProductAttributeCatalog.GetProductSettings(type)?.DefaultCurrency))
            .Where(code => code is not null)
            .GroupBy(code => code, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault()?
            .Key;

        return ofProducts ?? (currencies.Count > 0 ? currencies[0].CurrencyCode : null);

        string Find(string code)
            => string.IsNullOrWhiteSpace(code) ? null : currencies.FirstOrDefault(currency => string.Equals(currency.CurrencyCode, code.Trim(), StringComparison.OrdinalIgnoreCase))?.CurrencyCode;
    }
}
