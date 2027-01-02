namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Says which currencies the business buys in, so every purchase order has a known one, whichever way it was made: an
/// approval policy of a currency never matches an order without one.
/// </summary>
public interface IPurchaseCurrencyProvider
{
    /// <summary>
    /// Gets the currency a purchase order that names none is in.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The currency's code, or <see langword="null"/> when the site has none.</returns>
    Task<string> GetDefaultAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a purchase order can be in a currency: one the site manages, or any known one while it manages none.
    /// </summary>
    /// <param name="currency">The currency's code.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    Task<bool> IsAcceptedAsync(string currency, CancellationToken cancellationToken = default);
}
