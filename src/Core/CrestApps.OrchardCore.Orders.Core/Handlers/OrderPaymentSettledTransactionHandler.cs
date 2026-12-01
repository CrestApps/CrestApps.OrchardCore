using CrestApps.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Core.Handlers;

/// <summary>
/// When the transaction for an order paid later is paid, records that the money arrived and lets the order's handlers
/// deliver what they held back, such as downloads and memberships. A balance the customer chose to pay in installments
/// is replaced by an installment plan, whose payments name the plan rather than the order: the order is released once
/// the plan is paid in full.
/// </summary>
public sealed class OrderPaymentSettledTransactionHandler : TransactionEventHandlerBase, IInstallmentPlanEventHandler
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
        // abandoned or canceled leaves the purchase unpaid, so a plan's paid first period never delivers it. One replaced by
        // an installment plan counts as paid once the plan is.
        if ((transaction.Recurrence is null && !paid) ||
            others.Any(balance => balance.Recurrence is null && !IsPaid(order, balance)))
        {
            return;
        }

        if (others.Any(IsOwedNow) || (!paid && !others.Any(other => IsPaid(order, other))))
        {
            return;
        }

        await SettleAsync(order, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A plan with a payment canceled along the way leaves the purchase unpaid.
        if (!context.IsPaidInFull)
        {
            return;
        }

        var plan = context.Plan;
        var source = string.IsNullOrEmpty(plan.SourceTransactionId)
            ? null
            : await _transactionStore.FindByIdAsync(plan.SourceTransactionId, cancellationToken);

        // The order is the one the replaced balance was owed for, or the one the plan itself pays for.
        var orderId = string.Equals(source?.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal)
            ? source.ReferenceId
            : string.Equals(plan.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ? plan.ReferenceId : null;

        if (string.IsNullOrEmpty(orderId) ||
            await _orderStore.FindByIdAsync(orderId, cancellationToken) is not { } order ||
            order.IsPaymentCollected ||
            order.Status == OrderStatus.Canceled)
        {
            return;
        }

        var others = Array.Empty<Transaction>();

        if (source is not null)
        {
            // Remembered on the order, so another balance of the same purchase paid after the plan finds this one paid.
            var paidByPlans = order.TryGet<OrderPlanPaidBalances>(out var stored) && stored is not null ? stored : new OrderPlanPaidBalances();

            if (!paidByPlans.TransactionIds.Contains(source.ItemId, StringComparer.Ordinal))
            {
                paidByPlans.TransactionIds.Add(source.ItemId);
                order.Put(paidByPlans);
            }

            others = await GetOtherBalancesAsync(source, cancellationToken);
        }

        if (others.Any(balance => balance.Recurrence is null && !IsPaid(order, balance)) || others.Any(IsOwedNow))
        {
            await _orderStore.UpdateAsync(order, cancellationToken);

            return;
        }

        await SettleAsync(order, cancellationToken);
    }

    // The money is in: what the order's handlers held back, such as downloads and memberships, is delivered. Once only:
    // the callers return for an order whose payment is collected already.
    private async Task SettleAsync(Order order, CancellationToken cancellationToken)
    {
        order.PaymentSettledUtc = _clock.UtcNow;
        order.ModifiedUtc = order.PaymentSettledUtc.Value;

        await _orderStore.UpdateAsync(order, cancellationToken);

        await _orderHandlers.InvokeAsync((handler, context) => handler.PaymentSettledAsync(context, cancellationToken), new OrderPaidContext(order), _logger);
    }

    // A balance paid, or one an installment plan replaced and was paid in full for.
    private static bool IsPaid(Order order, Transaction balance)
        => balance.Status == TransactionStatus.Paid ||
            (order.TryGet<OrderPlanPaidBalances>(out var paidByPlans) && paidByPlans?.TransactionIds.Contains(balance.ItemId, StringComparer.Ordinal) == true);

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
