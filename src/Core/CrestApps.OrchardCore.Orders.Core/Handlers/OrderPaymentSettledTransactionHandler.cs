using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Core.Handlers;

/// <summary>
/// When the transaction for an order paid later is paid, records that the money arrived and lets the order's handlers
/// deliver what they held back, such as downloads and memberships.
/// </summary>
public sealed class OrderPaymentSettledTransactionHandler : TransactionEventHandlerBase
{
    private readonly IOrderStore _orderStore;
    private readonly ITransactionStore _transactionStore;
    private readonly IEnumerable<IOrderEventHandler> _orderHandlers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderPaymentSettledTransactionHandler"/> class.
    /// </summary>
    public OrderPaymentSettledTransactionHandler(
        IOrderStore orderStore,
        ITransactionStore transactionStore,
        IEnumerable<IOrderEventHandler> orderHandlers,
        IClock clock,
        ILogger<OrderPaymentSettledTransactionHandler> logger)
    {
        _orderStore = orderStore;
        _transactionStore = transactionStore;
        _orderHandlers = orderHandlers;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task StatusChangedAsync(Transaction transaction, TransactionStatus previous, TransactionStatus current, CancellationToken cancellationToken = default)
    {
        // A balance paid may release the order, and so may the end of the last balance still owed beside one already paid:
        // a plan canceled, or its first debt failed, never gets paid, so waiting for it would hold the purchase for good.
        var paid = current == TransactionStatus.Paid;

        if (!(paid || IsClosedUnpaid(current)) ||
            !string.Equals(transaction?.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(transaction.ReferenceId))
        {
            return;
        }

        var order = await _orderStore.FindByIdAsync(transaction.ReferenceId, cancellationToken);

        if (order is null || order.IsPaymentCollected || order.Status == OrderStatus.Canceled)
        {
            return;
        }

        var others = await GetOtherBalancesAsync(transaction, cancellationToken);

        // A one-time balance is what the order bought outright: it releases the order only once paid. One that failed, was
        // abandoned or canceled leaves the purchase unpaid, so a plan's paid first period never delivers it.
        if ((transaction.Recurrence is null && !paid) ||
            others.Any(balance => balance.Recurrence is null && balance.Status != TransactionStatus.Paid))
        {
            return;
        }

        if (others.Any(IsOwedNow) || (!paid && !others.Any(other => other.Status == TransactionStatus.Paid)))
        {
            return;
        }

        order.PaymentSettledUtc = _clock.UtcNow;
        order.ModifiedUtc = order.PaymentSettledUtc.Value;

        await _orderStore.UpdateAsync(order, cancellationToken);

        await _orderHandlers.InvokeAsync((handler, context) => handler.PaymentSettledAsync(context, cancellationToken), new OrderPaidContext(order), _logger);
    }

    // An order paid later can owe more than one balance, for example a one-time purchase and the first period of a plan
    // bought with it. What the order held back is delivered only once none of them is still owed, so paying the plan's
    // small balance doesn't release the large purchase. Later cycles of a plan bill new periods and don't hold the order.
    private async Task<Transaction[]> GetOtherBalancesAsync(Transaction changed, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(changed.CheckoutSessionId))
        {
            return [];
        }

        var transactions = await _transactionStore.GetByCheckoutSessionAsync(changed.CheckoutSessionId, cancellationToken) ?? [];

        return [.. transactions.Where(candidate =>
            !string.Equals(candidate.ItemId, changed.ItemId, StringComparison.Ordinal) &&
            string.Equals(candidate.ReferenceType, changed.ReferenceType, StringComparison.Ordinal) &&
            string.Equals(candidate.ReferenceId, changed.ReferenceId, StringComparison.Ordinal) &&
            (candidate.Recurrence?.CycleNumber ?? 1) <= 1)];
    }

    // A balance still owed now. A trial's or a delayed start's first debt covers a period that hasn't begun, so it is owed
    // only once that period starts, and a balance that failed, was abandoned, canceled or refunded will never be paid.
    private bool IsOwedNow(Transaction candidate)
        => candidate.Status is not (TransactionStatus.Paid or TransactionStatus.Refunded) &&
            !IsClosedUnpaid(candidate.Status) &&
            (candidate.Recurrence is null || candidate.Recurrence.PeriodStartUtc <= _clock.UtcNow);

    private static bool IsClosedUnpaid(TransactionStatus status)
        => status is TransactionStatus.Canceled or TransactionStatus.Failed or TransactionStatus.Abandoned;
}
