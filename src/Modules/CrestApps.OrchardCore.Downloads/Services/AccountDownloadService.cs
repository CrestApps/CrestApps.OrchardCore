using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Downloads.Services;

/// <summary>
/// Everything a customer can download, from all their paid orders, shared by their Downloads page
/// (<c>AccountDownloadsController</c>) and <c>listMyDownloads</c>: what still works first, newest first. It makes no
/// download link; only the page adds them, for the customer it shows them to.
/// </summary>
public sealed class AccountDownloadService
{
    /// <summary>
    /// How many of the customer's most recent paid orders are read: enough for a page of downloads; older ones stay on
    /// each order's page.
    /// </summary>
    public const int MaxOrders = 200;

    private readonly IOrderStore _orderStore;
    private readonly DownloadService _downloads;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountDownloadService"/> class.
    /// </summary>
    /// <param name="orderStore">The order store.</param>
    /// <param name="downloads">The download service.</param>
    /// <param name="clock">The clock.</param>
    public AccountDownloadService(IOrderStore orderStore, DownloadService downloads, IClock clock)
    {
        _orderStore = orderStore;
        _downloads = downloads;
        _clock = clock;
    }

    /// <summary>
    /// Lists a customer's downloads.
    /// </summary>
    /// <param name="userId">The customer's user id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The downloads, what still works first, newest first; none for an empty user id.</returns>
    public async Task<IReadOnlyList<AccountDownload>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var (_, orders) = await _orderStore.PageAsync(new OrderQuery
        {
            UserId = userId,
            Statuses = [OrderStatus.Paid],
        }, 0, MaxOrders, cancellationToken);

        var now = _clock.UtcNow;
        var downloads = new List<AccountDownload>();

        foreach (var order in orders)
        {
            foreach (var entitlement in await _downloads.ListAsync(order.ItemId, cancellationToken))
            {
                downloads.Add(new AccountDownload(order, entitlement, DownloadService.GetProblem(entitlement, now)));
            }
        }

        return [.. downloads
            .OrderBy(download => download.Problem == DownloadProblem.None ? 0 : 1)
            .ThenByDescending(download => download.Entitlement.CreatedUtc)];
    }
}

/// <summary>
/// One file a customer can download, with the order it came with and whether its link still works.
/// </summary>
/// <param name="Order">The order.</param>
/// <param name="Entitlement">The entitlement.</param>
/// <param name="Problem">Why the link doesn't work, or <see cref="DownloadProblem.None"/>.</param>
public sealed record AccountDownload(Order Order, DownloadEntitlement Entitlement, DownloadProblem Problem);
