using CrestApps.OrchardCore.Orders.Core.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// Looks at an order paid later again once a payment of one of its balances is committed, and releases what the order
/// held back when every balance turns out to be paid.
/// </summary>
/// <remarks>
/// An order can owe more than one balance. Two paid at the same moment are recorded in two units of work, neither of
/// which sees the other's payment, so each leaves the order to the other. Each looks again after its own commit, and
/// the later of the two sees both. The order's lock and the settled time saved on it keep the release to one. The look is
/// kept in memory until then, so one lost with the process is made up for by <see cref="OrderSettlementSweeper"/>.
/// </remarks>
public sealed class OrderSettlementRecheck
{
    private const int MaxTries = 3;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IOrderStore _orderStore;
    private readonly OrderPaymentSettledTransactionHandler _settlement;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderSettlementRecheck"/> class.
    /// </summary>
    /// <param name="orderStore">The order store.</param>
    /// <param name="settlement">Releases an order whose balances are paid.</param>
    /// <param name="distributedLock">The lock each order is released under.</param>
    /// <param name="session">The YesSql session the release is committed with.</param>
    /// <param name="logger">The logger.</param>
    public OrderSettlementRecheck(
        IOrderStore orderStore,
        OrderPaymentSettledTransactionHandler settlement,
        IDistributedLock distributedLock,
        ISession session,
        ILogger<OrderSettlementRecheck> logger)
    {
        _orderStore = orderStore;
        _settlement = settlement;
        _distributedLock = distributedLock;
        _session = session;
        _logger = logger;
    }

    /// <summary>
    /// Has the order looked at again once the current unit of work is committed.
    /// </summary>
    /// <param name="orderId">The order's id.</param>
    /// <param name="checkoutSessionId">The checkout the order's balances are owed from.</param>
    public static void Schedule(string orderId, string checkoutSessionId)
    {
        if (string.IsNullOrEmpty(checkoutSessionId))
        {
            return;
        }

        ShellScope.AddDeferredTask(_ => RunAsync(orderId, checkoutSessionId));
    }

    // Each try has a scope of its own: a unit of work that failed on an order somebody saved meanwhile can't be used again. It
    // takes no cancellation token: what a delivery told the buyer, such as a gift card's code, is only true once it is saved.
    internal static async Task<bool> RunAsync(string orderId, string checkoutSessionId)
    {
        for (var tries = 1; ; tries++)
        {
            try
            {
                var released = false;

                await ShellScope.UsingChildScopeAsync(async scope =>
                    released = await scope.ServiceProvider.GetRequiredService<OrderSettlementRecheck>().CheckAsync(orderId, checkoutSessionId));

                return released;
            }
            catch (ConcurrencyException) when (tries < MaxTries)
            {
                // The order was saved at the same moment, so it's read again.
            }
        }
    }

    /// <summary>
    /// Releases the order when all its balances are paid, and commits it.
    /// </summary>
    /// <param name="orderId">The order's id.</param>
    /// <param name="checkoutSessionId">The checkout the order's balances are owed from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the order was released.</returns>
    public async Task<bool> CheckAsync(string orderId, string checkoutSessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(orderId);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync("ORDER_SETTLE_" + orderId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // Often the request that holds it is delivering this very order, so there is nothing to tell staff.
            _logger.LogWarning("Order '{OrderId}' could not be looked at again after a payment, because its lock was busy. The sweep looks at it again.", orderId);

            return false;
        }

        await using (locker)
        {
            if (await _orderStore.FindByIdAsync(orderId, cancellationToken) is not { } order ||
                !await _settlement.ReleaseIfPaidAsync(order, checkoutSessionId, cancellationToken))
            {
                return false;
            }

            // Committed before the lock is let go, so the other payment's look finds the order released.
            await _session.SaveChangesAsync(cancellationToken);

            return true;
        }
    }
}
