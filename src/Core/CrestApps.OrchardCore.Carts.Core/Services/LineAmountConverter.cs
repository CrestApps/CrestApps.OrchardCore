using CrestApps.OrchardCore.Products.Core.Services;

namespace CrestApps.OrchardCore.Carts.Core.Services;

/// <summary>
/// Converts amounts in a product's own currency, such as an add-on's price, into the currency its cart line is priced in.
/// </summary>
internal sealed class LineAmountConverter
{
    private readonly IShopperCurrency _shopperCurrency;
    private readonly ResolvedLine _line;

    /// <summary>
    /// Initializes a new instance of the <see cref="LineAmountConverter"/> class.
    /// </summary>
    /// <param name="shopperCurrency">Converts at the rates of the store's markets.</param>
    /// <param name="line">The line, with its product and price.</param>
    public LineAmountConverter(IShopperCurrency shopperCurrency, ResolvedLine line)
    {
        _shopperCurrency = shopperCurrency;
        _line = line;
    }

    /// <summary>
    /// Gets whether an amount couldn't be converted, so the line has no price it can be sold at.
    /// </summary>
    public bool HasFailed { get; private set; }

    /// <summary>
    /// Converts an amount. One that can't be converted counts as nothing, and sets <see cref="HasFailed"/>.
    /// </summary>
    /// <param name="amount">The amount, in the product's own currency.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The amount in the line's currency.</returns>
    public async Task<decimal> ConvertAsync(decimal amount, CancellationToken cancellationToken)
    {
        var from = _line.Product?.Currency;
        var to = _line.Price?.Currency;

        if (amount == 0m || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        if (_shopperCurrency is not null &&
            await _shopperCurrency.ConvertAsync(amount, from, to, isPrice: false, cancellationToken) is { } converted)
        {
            return converted;
        }

        HasFailed = true;

        return 0m;
    }
}
