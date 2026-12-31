using CrestApps.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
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
    private readonly IPaymentIssueRecorder _paymentIssues;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderPaymentSettledTransactionHandler"/> class.
    /// </summary>
    public OrderPaymentSettledTransactionHandler(
        IOrderStore orderStore,
        ITransactionStore transactionStore,
        IEnumerable<IOrderEventHandler> orderHandlers,
        IClock clock,
        ILogger<OrderPaymentSettledTransactionHandler> logger,
        IStringLocalizer<OrderPaymentSettledTransactionHandler> stringLocalizer,
        IPaymentIssueRecorder paymentIssues = null)
    {
        _orderStore = orderStore;
        _transactionStore = transactionStore;
        _orderHandlers = orderHandlers;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
        _paymentIssues = paymentIssues;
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
        if (transaction.Recurrence is null && !paid)
        {
            return;
        }

        if (others.Any(balance => balance.Recurrence is null && !IsPaid(order, balance)) ||
            others.Any(IsOwedNow) ||
            (!paid && !others.Any(other => IsPaid(order, other))))
        {
            // Another balance paid at this same moment isn't committed yet, so each payment sees the other one owed and
            // neither releases the order. It is looked at again once this one is committed.
            OrderSettlementRecheck.Schedule(order.ItemId, transaction.CheckoutSessionId);

            return;
        }

        var failures = await SettleAsync(order, cancellationToken);

        if (failures.Count > 0)
        {
            await RecordNotDeliveredAsync(order, failures, cancellationToken);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="AggregateException">
    /// Something the order held back could not be delivered. The caller drops what this changed, the settlement included,
    /// and tries the whole completion again later.
    /// </exception>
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
            OrderSettlementRecheck.Schedule(order.ItemId, source.CheckoutSessionId);

            return;
        }

        var failures = await SettleAsync(order, cancellationToken);

        if (failures.Count > 0)
        {
            throw new AggregateException($"Order '{order.ItemId}' is paid by its installment plan, but not everything it held back could be delivered.", failures);
        }
    }

    /// <summary>
    /// Returns whether an order still has something to deliver once it is paid. One the store gave the money back for in full
    /// has nothing, although a refund as store credit leaves its balances paid.
    /// </summary>
    /// <param name="order">The order.</param>
    internal static bool HoldsBack(Order order)
        => !order.IsPaymentCollected && order.Status != OrderStatus.Canceled && order.RefundStatus != OrderRefundStatus.Refunded;

    /// <summary>
    /// Releases an order whose balances are all paid, as they are stored now. Called after a payment is committed, for
    /// balances paid at the same moment (<see cref="OrderSettlementRecheck"/>).
    /// </summary>
    /// <param name="order">The order, read after the payment was committed.</param>
    /// <param name="checkoutSessionId">The checkout the balances are owed from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the order was released.</returns>
    public async Task<bool> ReleaseIfPaidAsync(Order order, string checkoutSessionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!HoldsBack(order))
        {
            return false;
        }

        var balances = await GetBalancesAsync(checkoutSessionId, CheckoutReferenceTypes.Order, order.ItemId, cancellationToken);

        if (!balances.Any(balance => IsPaid(order, balance)) ||
            balances.Any(balance => !IsPaid(order, balance) && (balance.Recurrence is null || IsOwedNow(balance))))
        {
            return false;
        }

        var failures = await SettleAsync(order, cancellationToken);

        if (failures.Count > 0)
        {
            await RecordNotDeliveredAsync(order, failures, cancellationToken);
        }

        return true;
    }

    // The money is in: what the order's handlers held back, such as downloads and memberships, is delivered. Once only:
    // the callers return for an order whose payment is collected already, so a delivery that failed is returned to the
    // caller, which has it tried again or tells staff. One that fails doesn't stop the others.
    private async Task<List<Exception>> SettleAsync(Order order, CancellationToken cancellationToken)
    {
        order.PaymentSettledUtc = _clock.UtcNow;
        order.ModifiedUtc = order.PaymentSettledUtc.Value;

        await _orderStore.UpdateAsync(order, cancellationToken);

        var context = new OrderPaidContext(order);
        var failures = new List<Exception>();

        foreach (var handler in _orderHandlers)
        {
            try
            {
                await handler.PaymentSettledAsync(context, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "{Handler} could not deliver what order '{OrderId}' held back until it was paid.", handler.GetType().Name, order.ItemId);

                failures.Add(exception);
            }
        }

        return failures;
    }

    // The payment is recorded and stays so, and nothing calls the handlers for this order again: staff are asked to
    // deliver by hand, or the buyer would have paid for something that never arrives.
    private async Task RecordNotDeliveredAsync(Order order, List<Exception> failures, CancellationToken cancellationToken)
    {
        if (_paymentIssues is null)
        {
            return;
        }

        await _paymentIssues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.OrderNotDelivered,
            Message = S["Order {0} was paid, but not everything it held back until then could be delivered. Check the order's downloads, memberships and gift cards, and give the buyer what is missing by hand.", order.OrderNumber],
            Error = string.Join(" ", failures.Select(failure => failure.Message)),
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
            Amount = order.Total,
            Currency = order.Currency,
        }, cancellationToken);
    }

    // A balance paid, or one an installment plan replaced and was paid in full for.
    private static bool IsPaid(Order order, Transaction balance)
        => balance.Status == TransactionStatus.Paid ||
            (order.TryGet<OrderPlanPaidBalances>(out var paidByPlans) && paidByPlans?.TransactionIds.Contains(balance.ItemId, StringComparer.Ordinal) == true);

    // An order paid later can owe more than one balance, for example a one-time purchase and the first period of a plan
    // bought with it. What the order held back is delivered only once none of them is still owed, so paying the plan's
    // small balance doesn't release the large purchase. Later cycles of a plan bill new periods and don't hold the order.
    private async Task<Transaction[]> GetOtherBalancesAsync(Transaction changed, CancellationToken cancellationToken)
        => [.. (await GetBalancesAsync(changed.CheckoutSessionId, changed.ReferenceType, changed.ReferenceId, cancellationToken))
            .Where(candidate => !string.Equals(candidate.ItemId, changed.ItemId, StringComparison.Ordinal))];

    private async Task<Transaction[]> GetBalancesAsync(string checkoutSessionId, string referenceType, string referenceId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(checkoutSessionId))
        {
            return [];
        }

        var transactions = await _transactionStore.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken) ?? [];

        return [.. transactions.Where(candidate =>
            string.Equals(candidate.ReferenceType, referenceType, StringComparison.Ordinal) &&
            string.Equals(candidate.ReferenceId, referenceId, StringComparison.Ordinal) &&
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
