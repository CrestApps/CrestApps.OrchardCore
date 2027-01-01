using CrestApps.OrchardCore.Carts.Core.Models;

namespace CrestApps.OrchardCore.Carts.Core.Services;

/// <summary>
/// Pricing for modules that put a cart together from products they chose.
/// </summary>
public static class CartServiceExtensions
{
    /// <summary>
    /// Prices a cart in its currency, or, when its lines are all sold in others, in their own, as in a cart emptied and filled
    /// again. It's for a cart whose lines were changed since it got its currency, such as an agent's items.
    /// </summary>
    /// <param name="cartService">The cart service.</param>
    /// <param name="cart">The cart, in the currency its earlier lines were priced in, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The priced cart.</returns>
    public static async Task<CartPricing> PriceOrChangeCurrencyAsync(this ICartService cartService, Cart cart, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cartService);
        ArgumentNullException.ThrowIfNull(cart);

        var kept = cart.Currency;
        var pricing = await cartService.PriceAsync(cart, cancellationToken);
        var prices = pricing.Lines.Where(line => line.Price is not null).Select(line => line.Price).ToArray();

        // A line refused for another reason, such as one short of stock, is still sold in the currency its price is in. One
        // without a price says nothing about it.
        if (string.IsNullOrEmpty(kept) ||
            prices.Length == 0 ||
            prices.Any(price => string.Equals(price.Currency, kept, StringComparison.OrdinalIgnoreCase)))
        {
            return pricing;
        }

        cart.Currency = null;

        return await cartService.PriceAsync(cart, cancellationToken);
    }
}
