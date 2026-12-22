using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Records the disputes, or chargebacks, a gateway reports against an order's payment on the order, with a note, so
/// the store sees them on the order's page and in its list, and answers them in time. A payment the payer's bank returned
/// gets a note too: the order was fulfilled, or is about to be, for money that is gone.
/// </summary>
internal sealed class OrderDisputeRecorder : PaymentEventBase
{
    private readonly IOrderStore _orderStore;
    private readonly IOrderService _orderService;
    private readonly IClock _clock;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutSessionStore _sessionStore;

    internal readonly IStringLocalizer S;

    public OrderDisputeRecorder(
        IOrderStore orderStore,
        IOrderService orderService,
        IClock clock,
        IStringLocalizer<OrderDisputeRecorder> stringLocalizer,
        IPaymentAttemptStore attemptStore,
        ICheckoutSessionStore sessionStore)
    {
        _orderStore = orderStore;
        _orderService = orderService;
        _clock = clock;
        _attemptStore = attemptStore;
        _sessionStore = sessionStore;
        S = stringLocalizer;
    }

    public override async Task PaymentDisputeCreatedAsync(PaymentDisputeCreatedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await RecordAsync(context.GatewayId, context.OriginalTransactionId, context.DisputeReference, context.Amount, context.Currency, context.Reason, context.Status, isClosed: false, cancellationToken);
    }

    public override async Task PaymentDisputeUpdatedAsync(PaymentDisputeUpdatedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await RecordAsync(context.GatewayId, context.OriginalTransactionId, context.DisputeReference, context.Amount, context.Currency, context.Reason, context.Status, context.IsClosed, cancellationToken);
    }

    public override async Task PaymentReturnedAsync(PaymentReturnedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrEmpty(context.CheckoutSessionId) || await FindOrderOfCheckoutAsync(context.CheckoutSessionId, cancellationToken) is not { } order)
        {
            return;
        }

        order.ReturnedPaymentAttemptIds ??= [];

        // Told again after something else failed, it notes nothing twice. The note saves the order.
        if (order.ReturnedPaymentAttemptIds.Contains(context.PaymentAttemptId))
        {
            return;
        }

        order.ReturnedPaymentAttemptIds.Add(context.PaymentAttemptId);

        var formatted = ProductPriceFormatter.Format(context.Amount, context.Currency ?? order.Currency);
        var note = S["The payer's bank returned the payment of {0} made on this order ({1}). It is owed again; hold what hasn't been delivered yet.", formatted, context.Reason ?? context.ReasonCode];

        await _orderService.AddNoteAsync(order, note, OrderNoteKind.Event, null, cancellationToken);
    }

    private async Task RecordAsync(string gateway, string transactionId, string reference, decimal? amount, string currency, string reason, string status, bool isClosed, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(reference) || await FindOrderAsync(gateway, transactionId, cancellationToken) is not { } order)
        {
            return;
        }

        var now = _clock.UtcNow;
        order.Disputes ??= [];

        var dispute = order.Disputes.FirstOrDefault(entry => string.Equals(entry.Reference, reference, StringComparison.Ordinal));
        var isNew = dispute is null;

        // A webhook delivered twice, or the same status reported again, changes nothing and notes nothing.
        if (!isNew && string.Equals(dispute.Status, status, StringComparison.Ordinal) && dispute.IsClosed == isClosed)
        {
            return;
        }

        if (isNew)
        {
            dispute = new OrderDispute
            {
                Reference = reference,
                Gateway = gateway,
                CreatedUtc = now,
            };

            order.Disputes.Add(dispute);
        }

        dispute.Amount = amount ?? dispute.Amount;
        dispute.Currency = currency?.ToUpperInvariant() ?? dispute.Currency ?? order.Currency;
        dispute.Reason = reason ?? dispute.Reason;
        dispute.Status = status;
        dispute.IsClosed = isClosed;
        dispute.UpdatedUtc = now;

        await _orderStore.UpdateAsync(order, cancellationToken);

        var formatted = ProductPriceFormatter.Format(dispute.Amount, dispute.Currency ?? order.Currency);
        var note = isNew
            ? S["The payer disputed {0} with their bank ({1}). Respond from the payment provider's dashboard before its deadline.", formatted, OrderDisputeText.Reason(S, dispute.Reason)]
            : S["Dispute of {0}: {1}.", formatted, OrderDisputeText.Status(S, dispute.Status)];

        await _orderService.AddNoteAsync(order, note, OrderNoteKind.Event, null, cancellationToken);
    }

    // The dispute names the gateway's payment; the attempt that made it names the checkout, and the checkout its order.
    private async Task<Order> FindOrderAsync(string gateway, string transactionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(transactionId))
        {
            return null;
        }

        var found = await _attemptStore.PageAsync(1, 1, new PaymentAttemptQuery
        {
            ProviderKey = gateway,
            ProviderReference = transactionId,
        }, cancellationToken);

        var attempt = found.Entries.FirstOrDefault();

        if (attempt is null || string.IsNullOrEmpty(attempt.SessionId))
        {
            return null;
        }

        return await FindOrderOfCheckoutAsync(attempt.SessionId, cancellationToken);
    }

    private async Task<Order> FindOrderOfCheckoutAsync(string sessionId, CancellationToken cancellationToken)
    {
        var matches = await _sessionStore.GetManyAsync([sessionId], cancellationToken);
        var session = matches.Count > 0 ? matches[0] : null;

        return session is not null &&
            string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(session.ReferenceId)
                ? await _orderStore.FindByIdAsync(session.ReferenceId, cancellationToken)
                : null;
    }
}
