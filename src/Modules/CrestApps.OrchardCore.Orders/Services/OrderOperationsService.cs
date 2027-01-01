using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// What the store does to an order from its page: refund it, cancel it, resend its confirmation, and write notes.
/// </summary>
/// <remarks>
/// An order is paid one of two ways. Paid online at checkout, its money is the checkout's confirmed payments, refunded
/// through the checkout refund service. Paid later, its money is a transaction for the order, refunded or canceled
/// through the transaction commands. Either way the refund comes back through <see cref="OrderRefundRecorder"/>, which
/// records it on the order with who gave it.
/// </remarks>
public sealed class OrderOperationsService : IOrderOperationsService, IOrderRefundPlanner
{
    private const string RefundLockPrefix = "ORDER_REFUND_";

    // How often the note of a cancellation is tried, when the order changes at the same moment.
    private const int NoteTries = 3;

    private static readonly TimeSpan _refundLockTimeout = TimeSpan.FromSeconds(10);

    // A refund can go to several payments, each asked of its provider in turn.
    private static readonly TimeSpan _refundLockExpiration = TimeSpan.FromMinutes(5);

    private readonly IOrderStore _orderStore;
    private readonly IOrderService _orderService;
    private readonly OrderOperationScope _scope;
    private readonly OrderConfirmationSender _confirmationSender;
    private readonly ICheckoutEngine _checkoutEngine;
    private readonly ICheckoutTenderLedger _tenderLedger;
    private readonly ICheckoutRefundService _refundService;
    private readonly OrderPayments _payments;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public OrderOperationsService(
        IOrderStore orderStore,
        IOrderService orderService,
        OrderOperationScope scope,
        OrderConfirmationSender confirmationSender,
        ICheckoutEngine checkoutEngine,
        ICheckoutTenderLedger tenderLedger,
        ICheckoutRefundService refundService,
        OrderPayments payments,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        IServiceProvider serviceProvider,
        ILogger<OrderOperationsService> logger,
        IStringLocalizer<OrderOperationsService> stringLocalizer)
    {
        _orderStore = orderStore;
        _orderService = orderService;
        _scope = scope;
        _confirmationSender = confirmationSender;
        _checkoutEngine = checkoutEngine;
        _tenderLedger = tenderLedger;
        _refundService = refundService;
        _payments = payments;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns whether money is still owed on a placed order, such as one paid by bank transfer before the money
    /// arrives.
    /// </summary>
    public async Task<bool> IsOwedAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        // Only a placed order can be owed: one paid offline, such as by bank transfer, before the money arrives.
        return order.Status == OrderStatus.Paid && (await GetTransactionsAsync(order, cancellationToken)).Any(IsOutstanding);
    }

    /// <summary>
    /// Returns what can still be refunded for the order, and what is still owed for it, such as through Pay Later
    /// or a bank transfer.
    /// </summary>
    public async Task<OrderMoney> GetMoneyAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var money = new OrderMoney { Currency = order.Currency };

        foreach (var (_, remaining) in await _payments.GetRefundablePaymentsAsync(order, cancellationToken))
        {
            money.Refundable += remaining;
        }

        // What a gift card or store credit paid can be put back on it.
        if (!string.IsNullOrEmpty(order.CheckoutSessionId))
        {
            money.Refundable += (await _tenderLedger.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken)).Sum(hold => hold.Amount - hold.ReturnedAmount);
        }

        foreach (var transaction in await GetTransactionsAsync(order, cancellationToken))
        {
            money.Refundable += Math.Max(0m, transaction.AmountPaid - transaction.AmountRefunded);

            if (IsOutstanding(transaction))
            {
                money.Outstanding += transaction.OutstandingAmount;
            }
        }

        // What was given back as store credit came out of what's refundable, though no payment was refunded.
        money.Refundable -= (order.Refunds ?? []).Where(refund => refund.RefundId?.StartsWith(OrderConstants.StoreCreditRefundPrefix, StringComparison.Ordinal) == true).Sum(refund => refund.Amount);
        money.Refundable = Money.Round(Math.Max(0m, money.Refundable), order.Currency);
        money.CanRefundAsStoreCredit = money.Refundable > 0m &&
            _serviceProvider.GetService<IOrderStoreCreditRefunder>() is { } refunder &&
            await refunder.CanRefundAsync(order, cancellationToken);
        money.Outstanding = Money.Round(money.Outstanding, order.Currency);

        return money;
    }

    /// <summary>
    /// Gives back <paramref name="amount"/> of what was paid for the order, or everything still refundable, newest
    /// payment first. With <paramref name="restock"/>, what the order sold goes back into stock once everything is
    /// refunded.
    /// </summary>
    public Task<OrderOperationResult> RefundAsync(Order order, decimal? amount, string reason, bool restock, string actorName, CancellationToken cancellationToken = default)
        => RefundAsync(order, amount, reason, restock, actorName, asStoreCredit: false, cancellationToken);

    /// <summary>
    /// Gives back <paramref name="amount"/> of what was paid for the order, or everything still refundable: newest
    /// payment first, or, with <paramref name="asStoreCredit"/>, as store credit for the buyer to spend later.
    /// </summary>
    /// <remarks>
    /// It is committed before it returns, on the order as it is then rather than on <paramref name="order"/>: read the order
    /// again to change or show it.
    /// </remarks>
    public async Task<OrderOperationResult> RefundAsync(Order order, decimal? amount, string reason, bool restock, string actorName, bool asStoreCredit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        // One refund of an order at a time, so each counts what the one before it gave back and is recorded on top of it.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(RefundLockPrefix + order.ItemId, _refundLockTimeout, _refundLockExpiration);

        if (!locked)
        {
            var busy = new OrderOperationResult();

            busy.Errors.Add(S["Another refund of this order is in progress. Try again in a moment."]);

            return busy;
        }

        await using (locker)
        {
            order = await ReadAgainAsync(order, cancellationToken);

            // From here on money moves, so what went back is recorded even when whoever asked for it is gone.
            var result = await RefundOneAtATimeAsync(order, amount, reason, restock, actorName, asStoreCredit, CancellationToken.None);

            await _session.SaveChangesAsync(CancellationToken.None);

            return result;
        }
    }

    // Saves what the session holds and reads the order as it is now. A refund is recorded on the order in a scope of its own,
    // so a copy read before it lacks that refund, and saving the copy would drop it.
    private async Task<Order> ReadAgainAsync(Order order, CancellationToken cancellationToken)
    {
        await _session.SaveChangesAsync(cancellationToken);

        // The session hands back the order it already loaded, so that copy is let go first.
        _session.Detach(order, OrderConstants.CollectionName);

        return await _orderStore.FindByIdAsync(order.ItemId, cancellationToken) ?? order;
    }

    private async Task<OrderOperationResult> RefundOneAtATimeAsync(Order order, decimal? amount, string reason, bool restock, string actorName, bool asStoreCredit, CancellationToken cancellationToken)
    {
        var result = new OrderOperationResult();
        var money = await GetMoneyAsync(order, cancellationToken);

        if (money.Refundable <= 0m)
        {
            result.Errors.Add(S["Nothing paid for this order can be refunded."]);

            return result;
        }

        if (amount is <= 0m)
        {
            result.Errors.Add(S["Enter an amount greater than zero."]);

            return result;
        }

        var left = Money.Round(amount ?? money.Refundable, order.Currency);

        if (left > money.Refundable)
        {
            result.Errors.Add(S["Only {0} can still be refunded for this order.", ProductPriceFormatter.Format(money.Refundable, order.Currency)]);

            return result;
        }

        _scope.ActorName = actorName;
        _scope.Restock = restock;
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (asStoreCredit)
        {
            if (_serviceProvider.GetService<IOrderStoreCreditRefunder>() is not { } refunder || !await refunder.RefundAsync(order, left, reason, actorName, cancellationToken))
            {
                result.Errors.Add(S["The refund couldn't be given as store credit. The buyer needs an account, and their credit may be in use at a checkout right now."]);

                return result;
            }

            order = await ReadAgainAsync(order, cancellationToken);

            // Recorded as one of the order's refunds, so what was refunded adds up to its total.
            await _orderService.RecordRefundAsync(order, new OrderRefund
            {
                RefundId = OrderConstants.StoreCreditRefundPrefix + global::OrchardCore.IdGenerator.GenerateId(),
                Amount = left,
                Currency = order.Currency,
                Reason = reason,
                CreatedUtc = _clock.UtcNow,
            }, restock, cancellationToken);

            await _orderService.AddNoteAsync(
                order,
                reason is null
                    ? S["Gave {0} back as store credit.", ProductPriceFormatter.Format(left, order.Currency)]
                    : S["Gave {0} back as store credit: {1}", ProductPriceFormatter.Format(left, order.Currency), reason],
                OrderNoteKind.Event,
                actorName,
                cancellationToken);

            result.Refunded = left;

            return result;
        }

        // The card is refunded first, up to what it paid; what a gift card or store credit paid goes back on it last. A
        // refund that fails stops there: what it was meant to give back never goes to another payment or balance instead.
        left = await RefundPaymentsAsync(order, left, reason, result, cancellationToken);

        if (result.Succeeded)
        {
            left = await RefundTransactionsAsync(order, left, reason, result, cancellationToken);
        }

        if (result.Succeeded)
        {
            left = await RefundTendersAsync(order, left, reason, result, cancellationToken);
        }

        result.Refunded = Money.Round((amount ?? money.Refundable) - left, order.Currency);

        // Whoever asked for the refund is shown its errors, so they also say what went back before it stopped.
        if (!result.Succeeded && result.Refunded > 0m)
        {
            result.Errors.Add(S["{0} was refunded before the refund stopped.", ProductPriceFormatter.Format(result.Refunded, order.Currency)]);
        }

        return result;
    }

    /// <summary>
    /// Plans where a refund would go, as <see cref="RefundAsync(Order, decimal?, string, bool, string, bool, CancellationToken)"/>
    /// would refund it, without refunding or saving anything: store credit, or the online payments newest first (stopping
    /// at one whose refund waits to be settled by hand), then the order's transactions (stopping at one that can't be
    /// refunded), then the balances the checkout used.
    /// Keep it in step with <c>RefundOneAtATimeAsync</c>, <c>RefundPaymentsAsync</c>, <c>RefundTransactionsAsync</c> and
    /// <c>RefundTendersAsync</c>.
    /// </summary>
    async Task<OrderRefundPlan> IOrderRefundPlanner.PlanRefundAsync(Order order, decimal amount, bool asStoreCredit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        var plan = new OrderRefundPlan();
        var left = Money.Round(amount, order.Currency);

        if (left <= 0m)
        {
            return plan;
        }

        if (asStoreCredit)
        {
            plan.Portions.Add(new OrderRefundPortion(OrderRefundPortionKind.StoreCredit, S["Store credit"], left, null, null));

            return plan;
        }

        foreach (var (attempt, remaining) in await _payments.GetRefundablePaymentsAsync(order, cancellationToken))
        {
            if (left <= 0m)
            {
                break;
            }

            var provider = _payments.GetProvider(attempt.ProviderKey);
            var description = string.IsNullOrWhiteSpace(provider?.DisplayName) ? attempt.ProviderKey : provider.DisplayName;
            var refunds = await _payments.GetRefundsAsync(attempt.TransactionId, cancellationToken);

            if (refunds.Any(existing => existing.Status == RefundStatus.PendingManualReview))
            {
                plan.Skipped.Add(new OrderRefundPortion(OrderRefundPortionKind.Payment, description, remaining, attempt.CreatedUtc, provider?.Capabilities?.SupportsRefunds));
                plan.StopReason = DescribeWaitingRefund();
                plan.NotCovered = left;

                return plan;
            }

            var portion = Math.Min(left, remaining);

            plan.Portions.Add(new OrderRefundPortion(OrderRefundPortionKind.Payment, description, portion, attempt.CreatedUtc, provider?.Capabilities?.SupportsRefunds));
            left = Money.Round(left - portion, order.Currency);
        }

        if (left > 0m && _serviceProvider.GetService<ITransactionCommandService>() is { } commands)
        {
            foreach (var transaction in await GetTransactionsAsync(order, cancellationToken))
            {
                var remaining = Math.Max(0m, transaction.AmountPaid - transaction.AmountRefunded);

                if (left <= 0m || remaining <= 0m)
                {
                    continue;
                }

                var portion = Math.Min(left, remaining);
                var description = string.IsNullOrWhiteSpace(transaction.SettlementMethod) ? transaction.Title : $"{transaction.Title} ({transaction.SettlementMethod})";
                var check = await commands.CheckRefundAsync(transaction.ItemId, portion, cancellationToken);

                if (!check.Succeeded)
                {
                    plan.Skipped.Add(new OrderRefundPortion(OrderRefundPortionKind.Transaction, description, remaining, transaction.SettledUtc ?? transaction.CreatedUtc, null));
                    plan.StopReason = string.Join(' ', check.Errors);
                    plan.NotCovered = left;

                    return plan;
                }

                plan.Portions.Add(new OrderRefundPortion(OrderRefundPortionKind.Transaction, description, portion, transaction.SettledUtc ?? transaction.CreatedUtc, null));
                left = Money.Round(left - portion, order.Currency);
            }
        }

        if (left > 0m && !string.IsNullOrEmpty(order.CheckoutSessionId))
        {
            var holds = await _tenderLedger.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken);
            var onBalances = Math.Max(0m, holds.Sum(hold => hold.Amount - hold.ReturnedAmount));
            var portion = Math.Min(left, onBalances);

            if (portion > 0m)
            {
                plan.Portions.Add(new OrderRefundPortion(OrderRefundPortionKind.Balance, string.Join(", ", holds.Select(hold => hold.Description).Distinct()), portion, null, null));
                left = Money.Round(left - portion, order.Currency);
            }
        }

        plan.NotCovered = left;

        return plan;
    }

    /// <summary>
    /// Cancels the order. A paid one can have everything refunded with it, and what it sold put back into stock;
    /// what is still owed through Pay Later is canceled, and an unpaid checkout is let go.
    /// </summary>
    public async Task<OrderOperationResult> CancelAsync(Order order, string note, bool refund, bool restock, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var result = new OrderOperationResult();

        if (order.Status == OrderStatus.Canceled)
        {
            result.Errors.Add(S["This order is canceled already."]);

            return result;
        }

        // Money on its way can't be stopped and would arrive for an order that no longer exists, so nothing is changed.
        if (await HasPaymentInFlightAsync(order, cancellationToken))
        {
            result.Errors.Add(S["A payment for this order is still being processed, so the order can't be canceled yet. Wait until the payment clears or fails."]);

            return result;
        }

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        _scope.ActorName = actorName;

        // Money is given back before the order is canceled, so a refund that fails leaves the order as it was.
        if (refund && (await GetMoneyAsync(order, cancellationToken)).Refundable > 0m)
        {
            var refunded = await RefundAsync(order, amount: null, note ?? S["The order was canceled."].Value, restock: false, actorName, cancellationToken);

            result.Refunded = refunded.Refunded;
            result.Messages.AddRange(refunded.Messages);

            if (!refunded.Succeeded)
            {
                result.Errors.AddRange(refunded.Errors);

                return result;
            }
        }

        // What Pay Later still has to collect is canceled, so the customer isn't reminded to pay for a canceled order.
        if (_serviceProvider.GetService<ITransactionCommandService>() is { } commands)
        {
            foreach (var transaction in (await GetTransactionsAsync(order, cancellationToken)).Where(IsOutstanding))
            {
                var canceled = await commands.CancelAsync(transaction.ItemId, note ?? S["The order was canceled."].Value, cancellationToken);

                if (!canceled.Succeeded)
                {
                    result.Errors.AddRange(canceled.Errors);

                    return result;
                }
            }
        }

        order = await _orderStore.FindByIdAsync(order.ItemId, cancellationToken) ?? order;

        var wasPaid = order.Status == OrderStatus.Paid;

        order.CancelNote = note;

        if (!await _orderService.CancelAsync(order, OrderCancelReason.CanceledByStore, restock && wasPaid, cancellationToken))
        {
            result.Errors.Add(S["This order can't be canceled."]);

            return result;
        }

        // Every checkout of the order that isn't finished is let go too, so none of them can still be paid and what they
        // hold, such as a promotion code's use, goes back. The order is canceled first, so the checkout's own cancellation
        // finds nothing left to do to it. One that can't be let go just now is refused by the payment gate, and money
        // already on its way is recorded for a refund when it arrives. Money a checkout took without completing is recorded
        // for a refund as the checkout is canceled.
        var checkouts = (await _payments.GetOpenCheckoutsAsync(order, cancellationToken))
            .Where(checkoutId => !wasPaid || !string.Equals(checkoutId, order.CheckoutSessionId, StringComparison.Ordinal))
            .ToList();

        if (checkouts.Count > 0)
        {
            // Saved before the checkouts are let go, each in a unit of work of its own. From here on the order is canceled, so
            // the rest is done even when whoever asked for it is gone.
            await _session.SaveChangesAsync(cancellationToken);
            cancellationToken = CancellationToken.None;
        }

        foreach (var checkoutId in checkouts)
        {
            try
            {
                var closed = await CancelCheckoutAsync(checkoutId, cancellationToken);

                if (closed is { Status: not CheckoutCompletionStatus.Canceled })
                {
                    _logger.LogWarning("Checkout session '{SessionId}' of canceled order '{OrderNumber}' could not be canceled: {Status}.", checkoutId, order.OrderNumber, closed.Status);
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Checkout session '{SessionId}' of canceled order '{OrderNumber}' could not be canceled.", checkoutId, order.OrderNumber);

                result.Messages.Add(S["A checkout of this order couldn't be closed. It takes no new payment, but it may have taken one before: look for it under Payments."]);
            }
        }

        string canceledNote = note is null ? S["Canceled the order."] : S["Canceled the order: {0}", note];

        if (checkouts.Count > 0)
        {
            await NoteSavedCancellationAsync(order, canceledNote, actorName);
        }
        else
        {
            await _orderService.AddNoteAsync(order, canceledNote, OrderNoteKind.Event, actorName, cancellationToken);
        }

        return result;
    }

    // The order is saved as canceled by now, so its note is saved by itself too: somebody who changes the order at that moment
    // would otherwise make the caller's next save fail, as if nothing had been canceled. The note is written on the order as it
    // is stored, so what was saved on it while its checkouts were canceled is kept.
    private async Task NoteSavedCancellationAsync(Order order, string note, string actorName)
    {
        if (ShellScope.Current is null)
        {
            await _orderService.AddNoteAsync(await ReadAgainAsync(order, CancellationToken.None), note, OrderNoteKind.Event, actorName, CancellationToken.None);

            return;
        }

        for (var tries = 1; tries <= NoteTries; tries++)
        {
            try
            {
                await ShellScope.UsingChildScopeAsync(async scope =>
                {
                    if (await scope.ServiceProvider.GetRequiredService<IOrderStore>().FindByIdAsync(order.ItemId, CancellationToken.None) is not { } stored)
                    {
                        return;
                    }

                    await scope.ServiceProvider.GetRequiredService<IOrderService>().AddNoteAsync(stored, note, OrderNoteKind.Event, actorName, CancellationToken.None);
                    await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
                });

                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "The note that order '{OrderNumber}' was canceled couldn't be saved at try {Try} of {Tries}.", order.OrderNumber, tries, NoteTries);
            }
        }
    }

    // Each checkout is canceled in a scope of its own. One that fails, or whose work meets someone else's, leaves a session
    // that saves nothing any more, so the order's other checkouts and its note would be dropped without a word.
    private async Task<CheckoutCompletionResult> CancelCheckoutAsync(string checkoutId, CancellationToken cancellationToken)
    {
        string reason = S["The store canceled the order."];

        if (ShellScope.Current is null)
        {
            return await _checkoutEngine.CancelAsync(checkoutId, reason, cancellationToken);
        }

        CheckoutCompletionResult result = null;

        await ShellScope.UsingChildScopeAsync(async scope =>
            result = await scope.ServiceProvider.GetRequiredService<ICheckoutEngine>().CancelAsync(checkoutId, reason, cancellationToken));

        return result;
    }

    /// <summary>
    /// Emails the order's confirmation to the customer again.
    /// </summary>
    public async Task<bool> ResendConfirmationAsync(Order order, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!await _confirmationSender.SendAsync(order, cancellationToken))
        {
            return false;
        }

        await _orderService.AddNoteAsync(order, S["Sent the confirmation again to {0}.", order.CustomerEmail], OrderNoteKind.Event, actorName, cancellationToken);

        return true;
    }

    private async Task<decimal> RefundPaymentsAsync(Order order, decimal left, string reason, OrderOperationResult result, CancellationToken cancellationToken)
    {
        if (left <= 0m)
        {
            return left;
        }

        foreach (var (attempt, remaining) in await _payments.GetRefundablePaymentsAsync(order, cancellationToken))
        {
            if (left <= 0m)
            {
                break;
            }

            var refunds = await _payments.GetRefundsAsync(attempt.TransactionId, cancellationToken);

            if (refunds.Any(existing => existing.Status == RefundStatus.PendingManualReview))
            {
                result.Errors.Add(DescribeWaitingRefund());

                return left;
            }

            var portion = Math.Min(left, remaining);
            PaymentRefund refund;

            try
            {
                refund = await _refundService.RequestRefundAsync(new RequestPaymentRefundContext
                {
                    SessionId = attempt.SessionId,
                    OriginalTransactionId = attempt.TransactionId,
                    Amount = portion,
                    Reason = reason,
                }, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                _logger.LogWarning(exception, "The refund of order '{OrderNumber}' was refused.", order.OrderNumber);

                result.Errors.Add(S["The refund couldn't be started. Another refund for this payment may still be in progress. Try again in a moment."]);

                return left;
            }

            switch (refund.Status)
            {
                case RefundStatus.Failed:
                case RefundStatus.Canceled:
                    result.Errors.Add(S["The refund of {0} failed: {1}", ProductPriceFormatter.Format(portion, order.Currency), refund.FailureReason ?? S["The provider did not say why."].Value]);

                    return left;

                case RefundStatus.PendingManualReview:
                    result.Messages.Add(S["This payment method can't refund automatically. The refund of {0} was recorded for you to settle by hand.", ProductPriceFormatter.Format(portion, order.Currency)]);
                    break;

                case RefundStatus.Succeeded:
                    break;

                default:
                    result.Messages.Add(S["The refund of {0} was submitted and is still being processed.", ProductPriceFormatter.Format(portion, order.Currency)]);
                    break;
            }

            left = Money.Round(left - portion, order.Currency);
        }

        return left;
    }

    private async Task<decimal> RefundTendersAsync(Order order, decimal left, string reason, OrderOperationResult result, CancellationToken cancellationToken)
    {
        if (left <= 0m || string.IsNullOrEmpty(order.CheckoutSessionId))
        {
            return left;
        }

        var before = await _tenderLedger.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken);
        var balances = string.Join(", ", before.Select(hold => hold.Description).Distinct());
        var returned = await _tenderLedger.ReturnAsync(order.CheckoutSessionId, left, reason ?? S["A refund of order {0}.", order.OrderNumber].Value, cancellationToken);

        if (returned <= 0m)
        {
            return left;
        }

        // What went back on each kind of balance, measured under the order's refund lock, so a till pays out only the cash
        // this refund put back.
        var after = await _tenderLedger.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken);

        foreach (var group in before.GroupBy(hold => hold.ProviderKey, StringComparer.Ordinal))
        {
            var put = group.Sum(hold => hold.Amount - hold.ReturnedAmount) - after.Where(hold => hold.ProviderKey == group.Key).Sum(hold => hold.Amount - hold.ReturnedAmount);

            if (put > 0m)
            {
                result.ReturnedToBalances[group.Key] = put;
            }
        }

        order = await ReadAgainAsync(order, cancellationToken);

        // Recorded as one of the order's refunds, like a card refund, so what was refunded adds up to its total.
        await _orderService.RecordRefundAsync(order, new OrderRefund
        {
            RefundId = OrderConstants.TenderRefundPrefix + global::OrchardCore.IdGenerator.GenerateId(),
            Amount = returned,
            Currency = order.Currency,
            Reason = reason,
            CreatedUtc = _clock.UtcNow,
        }, _scope.Restock, cancellationToken);

        await _orderService.AddNoteAsync(
            order,
            S["Put {0} back on {1}.", ProductPriceFormatter.Format(returned, order.Currency), balances],
            OrderNoteKind.Event,
            _scope.ActorName,
            cancellationToken);

        return Money.Round(left - returned, order.Currency);
    }

    private async Task<decimal> RefundTransactionsAsync(Order order, decimal left, string reason, OrderOperationResult result, CancellationToken cancellationToken)
    {
        if (left <= 0m || _serviceProvider.GetService<ITransactionCommandService>() is not { } commands)
        {
            return left;
        }

        foreach (var transaction in await GetTransactionsAsync(order, cancellationToken))
        {
            var remaining = Math.Max(0m, transaction.AmountPaid - transaction.AmountRefunded);

            if (left <= 0m || remaining <= 0m)
            {
                continue;
            }

            var portion = Math.Min(left, remaining);
            var refunded = await commands.RefundAsync(transaction.ItemId, portion, reason, cancellationToken);

            if (!refunded.Succeeded)
            {
                result.Errors.AddRange(refunded.Errors);

                // Some of the transaction's payments may have been refunded before one failed.
                var given = refunded.Refunds
                    .Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled))
                    .Sum(refund => refund.RefundGrossAmount);

                return Money.Round(left - given, order.Currency);
            }

            left = Money.Round(left - portion, order.Currency);
        }

        return left;
    }

    private async Task<IReadOnlyList<Transaction>> GetTransactionsAsync(Order order, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<ITransactionStore>() is not { } transactions)
        {
            return [];
        }

        var page = await transactions.PageAsync(1, 50, new TransactionQuery
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, cancellationToken);

        return [.. page.Entries];
    }

    private async Task<bool> HasPaymentInFlightAsync(Order order, CancellationToken cancellationToken)
    {
        if (await _payments.HasPaymentInFlightAsync(order, cancellationToken))
        {
            return true;
        }

        if (_serviceProvider.GetService<IPaymentsInFlight>() is not { } paymentsInFlight)
        {
            return false;
        }

        foreach (var transaction in (await GetTransactionsAsync(order, cancellationToken)).Where(IsOutstanding))
        {
            if (await paymentsInFlight.FindAsync(transaction.ItemId, cancellationToken) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private string DescribeWaitingRefund()
        => S["A refund of this order's payment is waiting to be settled by hand. Mark it settled on the 'Refunds' page before starting another."];

    private static bool IsOutstanding(Transaction transaction)
        => transaction.OutstandingAmount > 0m && transaction.Status is TransactionStatus.Pending or TransactionStatus.Outstanding or TransactionStatus.PartiallyPaid;
}
