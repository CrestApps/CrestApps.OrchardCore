using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// Finds the orders paid later whose balances are all paid and that still hold back what was bought, and has each looked at
/// again (<see cref="OrderSettlementRecheck"/>). The look a payment takes after its commit is lost when the site stops at
/// that moment; without this, the buyer has paid and nothing is ever delivered.
/// </summary>
public sealed class OrderSettlementSweeper
{
    internal const int PageSize = 50;

    /// <summary>
    /// How far back payments are read: longer than a site is down for, short enough that an order staff settled by hand long
    /// ago is not delivered a second time.
    /// </summary>
    internal static readonly TimeSpan LookBack = TimeSpan.FromDays(3);

    // A payment just made is looked at by the request that made it.
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    private readonly ITransactionStore _transactionStore;
    private readonly IOrderStore _orderStore;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderSettlementSweeper"/> class.
    /// </summary>
    /// <param name="transactionStore">The transaction store, which holds what orders paid later owe.</param>
    /// <param name="orderStore">The order store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public OrderSettlementSweeper(
        ITransactionStore transactionStore,
        IOrderStore orderStore,
        IClock clock,
        ILogger<OrderSettlementSweeper> logger)
    {
        _transactionStore = transactionStore;
        _orderStore = orderStore;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Has every order looked at whose payments of the last days left it undelivered.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many orders were released.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        var released = 0;

        foreach (var (orderId, checkoutSessionId) in await FindCandidatesAsync(cancellationToken))
        {
            // An order that was begun is finished, so a site that stops only leaves the ones after it to the next sweep.
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                if (await OrderSettlementRecheck.RunAsync(orderId, checkoutSessionId))
                {
                    released++;

                    _logger.LogWarning("Order '{OrderId}' was paid, but the look at it after the payment was lost. What it held back is delivered now.", orderId);
                }
            }
            catch (Exception exception)
            {
                // One order that can't be looked at, a lock or a store that timed out included, doesn't keep the others from
                // it; the next sweep tries it again.
                _logger.LogError(exception, "Order '{OrderId}' could not be looked at again after its payment.", orderId);
            }
        }

        return released;
    }

    // The orders that hold something back, with a balance that was paid, or closed without being paid, in the last days.
    // Whether everything is paid is decided under the order's lock. The query finds the balances saved in the last days,
    // which are more: one is saved again for a note, or when its guest is merged into an account.
    private async Task<IReadOnlyCollection<(string OrderId, string CheckoutSessionId)>> FindCandidatesAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var query = new TransactionQuery
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            UpdatedFromUtc = now - LookBack,
            UpdatedBeforeUtc = now - Grace,
        };

        var candidates = new HashSet<(string OrderId, string CheckoutSessionId)>();

        for (var page = 1; !cancellationToken.IsCancellationRequested; page++)
        {
            var transactions = (await _transactionStore.PageAsync(page, PageSize, query, cancellationToken)).Entries.ToArray();

            var closed = transactions
                .Where(transaction => GetClosedUtc(transaction) >= query.UpdatedFromUtc &&
                    !string.IsNullOrEmpty(transaction.ReferenceId) &&
                    !string.IsNullOrEmpty(transaction.CheckoutSessionId))
                .ToArray();

            if (closed.Length > 0)
            {
                var waiting = (await _orderStore.GetAsync(closed.Select(transaction => transaction.ReferenceId).Distinct(StringComparer.Ordinal), cancellationToken))
                    .Where(OrderPaymentSettledTransactionHandler.HoldsBack)
                    .Select(order => order.ItemId)
                    .ToHashSet(StringComparer.Ordinal);

                candidates.UnionWith(closed
                    .Where(transaction => waiting.Contains(transaction.ReferenceId))
                    .Select(transaction => (transaction.ReferenceId, transaction.CheckoutSessionId)));
            }

            if (transactions.Length < PageSize)
            {
                break;
            }
        }

        return candidates;
    }

    // When the balance was paid or closed without being paid, or null when it is still owed.
    private static DateTime? GetClosedUtc(Transaction transaction)
        => transaction.Status switch
        {
            TransactionStatus.Paid => transaction.SettledUtc,
            TransactionStatus.Canceled or TransactionStatus.Failed or TransactionStatus.Abandoned => transaction.Events
                .Where(entry => entry.Type is TransactionEventType.Canceled or TransactionEventType.StatusChanged)
                .Max(entry => (DateTime?)entry.CreatedUtc),
            _ => null,
        };
}
