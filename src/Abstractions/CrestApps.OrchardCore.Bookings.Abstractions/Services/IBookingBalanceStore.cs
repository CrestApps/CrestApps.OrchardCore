using CrestApps.Core.Services;
using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Stores the balances of orders paid with a deposit, charged to the saved card when they fall due.
/// </summary>
public interface IBookingBalanceStore : ICatalog<BookingBalance>
{
    Task<BookingBalance> FindByOrderAsync(string orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists balances to charge now: scheduled, and due, or due to be tried again.
    /// </summary>
    Task<IReadOnlyList<BookingBalance>> ListDueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);
}
