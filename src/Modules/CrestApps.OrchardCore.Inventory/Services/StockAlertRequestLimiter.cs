using Microsoft.Extensions.Caching.Memory;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// Limits how many back-in-stock requests one visitor's address sends in an hour, on top of the limit per email address
/// (<see cref="StockAlertService.MaxPerEmailPerDay"/>), so neither the store's form nor <c>subscribeToStockAlert</c> can
/// be used to flood someone's inbox.
/// </summary>
public sealed class StockAlertRequestLimiter
{
    /// <summary>
    /// The most requests one address sends in an hour.
    /// </summary>
    public const int MaxPerAddressPerHour = 20;

    private readonly IMemoryCache _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="StockAlertRequestLimiter"/> class.
    /// </summary>
    /// <param name="cache">The memory cache the counts are kept in.</param>
    public StockAlertRequestLimiter(IMemoryCache cache)
    {
        _cache = cache;
    }

    /// <summary>
    /// Counts a request from an address, and says whether it is within the limit.
    /// </summary>
    /// <param name="address">The visitor's address, or <see langword="null"/> when it isn't known.</param>
    /// <returns><see langword="true"/> when the request may go ahead.</returns>
    public bool TryCount(string address)
    {
        var key = "stock-alerts:" + (string.IsNullOrEmpty(address) ? "unknown" : address);
        var tries = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);

            return new int[1];
        });

        return Interlocked.Increment(ref tries[0]) <= MaxPerAddressPerHour;
    }
}
