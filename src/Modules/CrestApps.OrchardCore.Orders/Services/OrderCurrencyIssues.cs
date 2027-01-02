using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Lists the orders whose currency staff have to look at under Commerce › Payment issues, one issue for each order, and closes
/// the issue once it's settled.
/// </summary>
public sealed class OrderCurrencyIssues
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    // Lazy, since a module that sends orders as documents needs the checkouts, and their payment gate needs this.
    private readonly Lazy<IEnumerable<IOrderDocumentSender>> _documentSenders;
    private readonly IOrderStore _orders;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IPaymentIssueRecorder _issueRecorder;
    private readonly IPaymentIssueStore _issues;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderCurrencyIssues"/> class.
    /// </summary>
    /// <param name="documentSenders">The modules that send orders as documents of theirs, for the currency of those.</param>
    /// <param name="orders">The orders.</param>
    /// <param name="distributedLock">The lock an order is listed under.</param>
    /// <param name="session">The YesSql session an issue is committed with.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="issueRecorder">Records an issue.</param>
    /// <param name="issues">The issues recorded before.</param>
    public OrderCurrencyIssues(
        Lazy<IEnumerable<IOrderDocumentSender>> documentSenders,
        IOrderStore orders,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        ILogger<OrderCurrencyIssues> logger,
        IStringLocalizer<OrderCurrencyIssues> stringLocalizer,
        IPaymentIssueRecorder issueRecorder = null,
        IPaymentIssueStore issues = null)
    {
        _documentSenders = documentSenders;
        _orders = orders;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
        _issueRecorder = issueRecorder;
        _issues = issues;
    }

    /// <summary>
    /// Lists an order that can't be paid for want of a currency, once however often it's asked, and commits it. Under the order's
    /// lock, so its pay link opened twice at the same moment doesn't list it twice.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="isBeingPaid">Whether a payment of it is on its way, which gives it a currency if it arrives.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task ReportUnpayableAsync(Order order, bool isBeingPaid = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(OrderPaymentGate.GetLockKey(order.ItemId), _lockTimeout, _lockExpiration);

        // Whoever holds it is listing the order, or taking a payment for it.
        if (!locked)
        {
            return;
        }

        await using (locker)
        {
            // Staff may have saved it, or its buyer paid it, since the caller read it. The session hands out the copy it already read,
            // however old it is, so that one is let go first.
            _session.Detach(order, OrderConstants.CollectionName);

            var current = await _orders.FindByIdAsync(order.ItemId, cancellationToken) ?? order;

            if (current.PaidUtc is not null || current.Status == OrderStatus.Canceled || !OrderCurrencyService.IsOnHold(current))
            {
                return;
            }

            await ReportUnpayableLockedAsync(current, isBeingPaid, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Does what <see cref="ReportUnpayableAsync"/> does for a caller that holds the order's lock, and commits.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="isBeingPaid">Whether a payment of it is on its way, which gives it a currency if it arrives.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task ReportUnpayableLockedAsync(Order order, bool isBeingPaid = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (isBeingPaid)
        {
            await ReportAsync(order, S["Order {0} was stored without a currency, and a payment of it is still being processed. When it arrives, the order gets its currency and this is resolved by itself. If it fails, open the order, choose 'Edit', check its prices and save it.", order.OrderNumber], cancellationToken);

            return;
        }

        var documentCurrency = await OrderDocumentLinks.GetCurrencyAsync(_documentSenders.Value, order, cancellationToken);

        await ReportAsync(order, (order.Invoice, documentCurrency) switch
        {
            (null, _) => S["Order {0} was stored without a currency, so it can't be paid. Ask the buyer to order again, or cancel it.", order.OrderNumber],
            (_, not null) => S["Order {0} was stored without a currency, and an invoice or estimate in {1} was made for it, so it can't be paid. When its products are priced in another currency, void the invoice or cancel the estimate first, or delete it while it's still a draft. Then open the order, choose 'Edit', check its prices and save it.", order.OrderNumber, documentCurrency],
            _ => S["Order {0} was stored without a currency, and something on it is priced in another one than the store's, so it can't be paid until the prices are checked. Open it, choose 'Edit', check its prices and save it. While the buyer's checkout is open, wait for it to end.", order.OrderNumber],
        }, cancellationToken);
    }

    /// <summary>
    /// Lists a paid order whose payments name no currency, or several.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="charged">The currencies its payments name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task ReportPaymentsAsync(Order order, IReadOnlyList<string> charged, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return ReportAsync(order, charged is { Count: > 1 }
            ? S["The payments of order {0} name different currencies ({1}), so the order was left without one. Look them up at the payment provider, then mark this as resolved.", order.OrderNumber, string.Join(", ", charged)]
            : S["Order {0} is paid, but no payment on record says in which currency, so the order was left without one. Look up how it was paid, then mark this as resolved.", order.OrderNumber], cancellationToken);
    }

    /// <summary>
    /// Lists an order that was charged in another currency than its products were priced in, or than it was in.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="charged">The currency it was charged in.</param>
    /// <param name="priced">The currency its products were priced in.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task ReportChargedInAnotherAsync(Order order, string charged, string priced, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.OrderChargedInAnotherCurrency,
            Message = S["Order {0} was charged in {1}, but its products were priced in {2} at the same number. Compare the two amounts and settle the difference with the buyer.", order.OrderNumber, charged, priced],
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
            Amount = order.Total,
            Currency = charged,
        }, cancellationToken);
    }

    /// <summary>
    /// Closes what <see cref="ReportUnpayableAsync"/> listed, once the order has a currency or was canceled without being paid.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="actorName">Who gave it its currency, or <see langword="null"/> for the store itself.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task CloseAsync(Order order, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var isCanceled = order.Status == OrderStatus.Canceled && order.PaidUtc is null;

        if (_issues is null || (string.IsNullOrEmpty(order.Currency) && !isCanceled) ||
            await _issues.FindByIdAsync(order.ItemId, cancellationToken) is not { Status: PaymentIssueStatus.Open } issue)
        {
            return;
        }

        issue.Status = PaymentIssueStatus.Resolved;
        issue.ResolvedUtc = _clock.UtcNow;
        issue.ResolvedBy = actorName;
        issue.ResolutionNote = string.IsNullOrEmpty(order.Currency) ? S["The order was canceled."] : S["The order is in {0} now.", order.Currency];

        await _issues.UpdateAsync(issue, cancellationToken);
    }

    // One issue for each order, under the order's own id, so asking again adds nothing. It opens again for an order that
    // still can't be paid, and for one that was paid since. What a person resolved after the payment is settled.
    private async Task ReportAsync(Order order, string message, CancellationToken cancellationToken)
    {
        if (_issues is not null && await _issues.FindByIdAsync(order.ItemId, cancellationToken) is { } issue)
        {
            var isOpen = issue.Status == PaymentIssueStatus.Open;

            if (order.PaidUtc is { } paid ? (isOpen ? issue.CreatedUtc : issue.ResolvedUtc ?? issue.CreatedUtc) < paid : !isOpen)
            {
                issue.Status = PaymentIssueStatus.Open;
                issue.Message = message;
                issue.ResolvedUtc = null;
                issue.ResolvedBy = null;
                issue.ResolutionNote = null;

                await _issues.UpdateAsync(issue, cancellationToken);
            }

            return;
        }

        await RecordAsync(new PaymentIssue
        {
            ItemId = order.ItemId,
            Kind = PaymentIssueKinds.OrderWithoutCurrency,
            Message = message,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, cancellationToken);
    }

    private async Task RecordAsync(PaymentIssue issue, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Order '{OrderId}' needs a look at its currency ({Kind}).", issue.ReferenceId, issue.Kind);

        if (_issueRecorder is not null)
        {
            await _issueRecorder.RecordAsync(issue, cancellationToken);
        }
    }
}
