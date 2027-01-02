using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Core.Handlers;

/// <summary>
/// Bills an order through the checkout, and marks it paid when the checkout completes.
/// </summary>
/// <remarks>
/// The lines billed are the order's frozen lines, not the cart's, so the customer pays exactly what they saw when
/// they checked out. Each line carries its quantity and its product's tax details.
/// </remarks>
public sealed class OrderCheckoutHandler : CheckoutHandlerBase
{
    private readonly IOrderStore _orderStore;
    private readonly IOrderService _orderService;
    private readonly IEnumerable<IOrderEventHandler> _orderHandlers;
    private readonly ICartStore _cartStore;
    private readonly ICheckoutPaymentProviderResolver _paymentProviderResolver;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IPaymentAttemptStore _paymentAttempts;
    private readonly IPaymentIssueRecorder _paymentIssues;
    private readonly IPaymentRefundStore _paymentRefunds;

    internal readonly IStringLocalizer S;

    public OrderCheckoutHandler(
        IOrderStore orderStore,
        IOrderService orderService,
        IEnumerable<IOrderEventHandler> orderHandlers,
        ICartStore cartStore,
        ICheckoutPaymentProviderResolver paymentProviderResolver,
        IClock clock,
        ILogger<OrderCheckoutHandler> logger,
        IStringLocalizer<OrderCheckoutHandler> stringLocalizer,
        IPaymentAttemptStore paymentAttempts = null,
        IPaymentIssueRecorder paymentIssues = null,
        IPaymentRefundStore paymentRefunds = null)
    {
        _paymentRefunds = paymentRefunds;
        _paymentAttempts = paymentAttempts;
        _paymentIssues = paymentIssues;
        _paymentProviderResolver = paymentProviderResolver;
        _orderStore = orderStore;
        _orderService = orderService;
        _orderHandlers = orderHandlers;
        _cartStore = cartStore;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    public override async Task ActivatingAsync(CheckoutFlowActivatingContext context)
    {
        var session = context.Session;

        if (!IsOrder(session) || string.IsNullOrEmpty(session.ReferenceId))
        {
            return;
        }

        var order = await _orderStore.FindByIdAsync(session.ReferenceId);

        if (order is null || order.Status == OrderStatus.Paid || OrderPayability.IsClosed(order))
        {
            // Nothing is billed, and completing leaves the order as it is.
            _logger.LogWarning("Checkout session '{SessionId}' was started for order '{OrderId}', which is missing, already paid or canceled.", session.SessionId, session.ReferenceId);

            return;
        }

        session.Currency = order.Currency;

        // What the buyer knows the order by, for a client that can't read the order itself.
        global::OrchardCore.Entities.EntityExtensions.Put(session, new Checkout.Models.CheckoutReferenceNumber { Number = order.OrderNumber });

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = OrderConstants.CheckoutStepKey,
            Title = S["Order"],
            Order = 0,
            Conceal = true,
            BillingItems = [.. order.Lines.Select(ToBillingItem)],
        });

        order.Status = OrderStatus.AwaitingPayment;
        order.CheckoutSessionId = session.SessionId;
        order.ModifiedUtc = _clock.UtcNow;

        // An order the store made for a buyer already knows who they are, so they needn't type it again.
        if (order.Invoice is not null && !string.IsNullOrEmpty(order.CustomerEmail) &&
            !global::OrchardCore.Entities.EntityExtensions.TryGet<CheckoutContactInfo>(session, out _))
        {
            global::OrchardCore.Entities.EntityExtensions.Put(session, new CheckoutContactInfo
            {
                DisplayName = order.CustomerName,
                Email = order.CustomerEmail,
                Phone = order.CustomerPhone,
            });
        }

        await _orderStore.UpdateAsync(order);
    }

    public override Task InitializingAsync(CheckoutFlowInitializingContext context)
    {
        // Concealment is decided per request, so the order step is hidden again every time the session loads. It
        // has nothing to ask; it carries the order's charges.
        foreach (var step in context.Flow.Session.Steps)
        {
            if (string.Equals(step.Key, OrderConstants.CheckoutStepKey, StringComparison.Ordinal))
            {
                step.Conceal = true;
            }
        }

        return Task.CompletedTask;
    }

    public override async Task CompletingAsync(CheckoutFlowCompletingContext context)
    {
        if (context.Flow.Session is not CheckoutSession session || !IsOrder(session))
        {
            return;
        }

        // Refusing rolls the completion back, so the payment is checked again rather than recorded against nothing.
        var order = await _orderStore.FindByIdAsync(session.ReferenceId)
            ?? throw new InvalidOperationException($"Checkout '{session.SessionId}' pays for order '{session.ReferenceId}', which does not exist.");

        if (await TakesNoPaymentAsync(session, order))
        {
            return;
        }

        if (!global::OrchardCore.Entities.EntityExtensions.TryGet<CheckoutInvoice>(session, out var invoice) || invoice.LineItems is not { Length: > 0 })
        {
            throw new InvalidOperationException($"Checkout '{session.SessionId}' for order '{order.OrderNumber}' bills nothing, so it cannot be completed.");
        }

        var now = _clock.UtcNow;

        // An order bump the buyer added on the payment step, and paid for, becomes a line of the order, so it's
        // sold from stock, shipped and reported like the rest.
        if (global::OrchardCore.Entities.EntityExtensions.TryGet<CheckoutOrderBump>(session, out var bump) &&
            invoice.LineItems.Any(item => item.ItemId == CheckoutOrderBump.BillingItemId) &&
            !order.Lines.Exists(line => line.LineId == CheckoutOrderBump.BillingItemId))
        {
            order.Lines.Add(new OrderLine
            {
                LineId = CheckoutOrderBump.BillingItemId,
                ContentItemId = bump.ContentItemId,
                ContentItemVersionId = bump.ContentItemVersionId,
                ContentType = bump.ContentType,
                Title = bump.Title,
                Sku = bump.Sku,
                Quantity = 1,
                UnitPrice = bump.UnitPrice,
                LineTotal = bump.UnitPrice,
                ProductType = bump.ProductType,
                ExcludeFromTax = bump.ExcludeFromTax,
                TaxCategoryCode = bump.TaxCategoryCode,
                TaxClassificationCode = bump.TaxClassificationCode,
                CategoryIds = bump.CategoryIds ?? [],
            });
            order.Subtotal += bump.UnitPrice;
        }

        // An order replaced by a newer one from the same cart is still what this payment bought.
        order.Status = OrderStatus.Paid;
        order.PaidUtc = now;

        // A promise to pay completes the checkout with nothing collected, so what delivers instantly waits for the money.
        order.PaymentDeferred = CheckoutPaymentDeferral.IsDeferred(session, _paymentProviderResolver);
        order.ModifiedUtc = now;
        order.CheckoutSessionId = session.SessionId;
        order.Total = invoice.GrandTotal;
        order.TaxAmount = invoice.TaxAmount;
        order.TaxLines = [.. invoice.TaxLines ?? []];

        // What the discounts took off, so the order's lines, shipping, discounts and tax add up to what was paid.
        order.Discounts = [.. (invoice.Discounts ?? [])
            .Where(discount => discount.Amount > 0m)
            .Select(discount => new OrderDiscount
            {
                Code = discount.IsAutomatic ? null : discount.Code,
                Description = discount.Description,
                Amount = discount.Amount,
                ProviderKey = discount.ProviderKey,
                Target = discount.Target,
            })];

        foreach (var line in order.Lines)
        {
            line.DiscountShare = invoice.LineItems.FirstOrDefault(item => item.ItemId == line.LineId)?.DiscountAmount;
        }

        // What a gift card or store credit paid toward the total, so the order shows how it was paid.
        order.Tenders = [.. (invoice.Tenders ?? [])
            .Where(tender => tender.Amount > 0m)
            .Select(tender => new OrderTender
            {
                ProviderKey = tender.ProviderKey,
                Reference = tender.Reference,
                Description = tender.Description,
                Amount = tender.Amount,
            })];

        // What the buyer entered at checkout is who this order is for, even when they changed a signed-in account's
        // name or email for it.
        if (global::OrchardCore.Entities.EntityExtensions.TryGet<CheckoutContactInfo>(session, out var contact))
        {
            order.CustomerName = Prefer(contact.DisplayName, order.CustomerName);
            order.CustomerEmail = Prefer(contact.Email, order.CustomerEmail);
            order.CustomerPhone = Prefer(contact.Phone, order.CustomerPhone);
            order.BillingAddress = contact.BillingAddress?.Clone() ?? order.BillingAddress;
        }

        if (global::OrchardCore.Entities.EntityExtensions.TryGet<CheckoutShippingInfo>(session, out var shipping) && shipping.Address is not null)
        {
            order.ShippingAddress = shipping.Address.Clone();
            order.Shipping = new OrderShipping
            {
                MethodId = shipping.MethodId,
                RateId = shipping.RateId,
                ZoneId = shipping.ZoneId,
                ProviderName = shipping.ProviderName,
                Name = shipping.Name,
                Description = shipping.Description,
                Amount = shipping.Amount,
                LocationId = shipping.LocationId,
            };
        }

        // Paying a quote is accepting it.
        if (order.Quote is { Status: OrderQuoteStatus.Sent } quote)
        {
            quote.Status = OrderQuoteStatus.Accepted;
            quote.RespondedUtc = _clock.UtcNow;
        }

        // Before anything hears of the sale, such as what hands the order's goods to its account.
        order.LeaveAccountPaidByAnother();

        await _orderStore.UpdateAsync(order);

        // In the same unit of work: a handler that can't record the sale, such as one that can't sell the stock just
        // now, rolls the completion back and the checkout retries it.
        var paid = new OrderPaidContext(order);

        foreach (var handler in _orderHandlers)
        {
            await handler.PaidAsync(paid);
        }

        if (paid.Oversold.Count > 0)
        {
            await ReportOversoldAsync(order, paid.Oversold);
        }

        await RemoveBoughtLinesAsync(order);
    }

    // The sale stands, since the buyer paid: the order says what it was sold over capacity, and staff hear about it so
    // they can refund the buyer or make room.
    private async Task ReportOversoldAsync(Order order, IReadOnlyList<string> items)
    {
        var list = string.Join("; ", items);

        // Saved with the note in this unit of work: what tells staff afterwards checks it, so a completion that's
        // rolled back tells nobody.
        order.OversoldUtc = _clock.UtcNow;

        _logger.LogWarning("Order '{OrderNumber}' was paid after what it held was taken by someone else, so it's sold over capacity: {Items}.", order.OrderNumber, list);

        await _orderService.AddNoteAsync(order, S["Paid after its hold ended, when this was no longer available: {0}. It's sold over capacity, so refund the buyer or make room.", list], OrderNoteKind.Event, authorName: null);

        var context = new OrderOversoldContext(order, items);

        foreach (var handler in _orderHandlers)
        {
            try
            {
                await handler.OversoldAsync(context);
            }
            catch (Exception ex)
            {
                // Telling staff must not undo a sale the buyer paid for.
                _logger.LogError(ex, "A handler failed to report that order '{OrderNumber}' is sold over capacity.", order.OrderNumber);
            }
        }
    }

    // A payment can have succeeded without its checkout completing, such as when the server stopped in between or what the
    // order holds couldn't be sold just then. Canceling the checkout leaves that payment as it is, so its money is recorded
    // for a refund together with the cancellation.
    public override async Task CancelingAsync(CheckoutFlowCancelingContext context, CancellationToken cancellationToken = default)
    {
        if (context.Flow.Session is not CheckoutSession session ||
            !IsOrder(session) ||
            string.IsNullOrEmpty(session.ReferenceId) ||
            _paymentAttempts is null ||
            _paymentIssues is null)
        {
            return;
        }

        var order = await _orderStore.FindByIdAsync(session.ReferenceId, cancellationToken);

        var recorded = await RecordNotAppliedAsync(session, order, order?.Status switch
        {
            null => "no longer exists",
            OrderStatus.Paid => "had already been paid through another checkout",
            OrderStatus.Canceled => "had been canceled",
            _ => "was still unpaid when its checkout was canceled",
        }, cancellationToken);

        if (!recorded)
        {
            throw new InvalidOperationException($"Checkout '{session.SessionId}' took money for order '{session.ReferenceId}' that could not be recorded for a refund, so it is not canceled.");
        }
    }

    public override Task FailedAsync(CheckoutFlowFailedContext context)
        => CancelOrderAsync(context.Flow.Session as CheckoutSession, OrderCancelReason.PaymentFailed);

    public override Task CanceledAsync(CheckoutFlowCanceledContext context)
        => CancelOrderAsync(context.Flow.Session as CheckoutSession, OrderCancelReason.CheckoutCanceled);

    public override Task ExpiredAsync(CheckoutFlowExpiredContext context)
        => CancelOrderAsync(context.Flow.Session as CheckoutSession, OrderCancelReason.CheckoutExpired);

    // A checkout that can no longer be paid ends its order, so what the order held is let go. An order since paid
    // through another checkout, or moved to one, is not this checkout's to cancel.
    private async Task CancelOrderAsync(CheckoutSession session, OrderCancelReason reason)
    {
        if (!IsOrder(session) || string.IsNullOrEmpty(session.ReferenceId))
        {
            return;
        }

        var order = await _orderStore.FindByIdAsync(session.ReferenceId);

        if (order is null || !string.Equals(order.CheckoutSessionId, session.SessionId, StringComparison.Ordinal))
        {
            return;
        }

        if (ReturnsToDraft(order))
        {
            order.Status = OrderStatus.Draft;
            order.CheckoutSessionId = null;
            await _orderStore.UpdateAsync(order);

            return;
        }

        await _orderService.CancelAsync(order, reason);
    }

    // An order the store sent the buyer to pay stays open when its checkout ends: the buyer can pay it again from its link.
    private static bool ReturnsToDraft(Order order)
        => order.Invoice is not null && order.Status == OrderStatus.AwaitingPayment;

    /// <summary>
    /// Takes what was bought out of the cart. Anything added to the cart after checking out stays in it.
    /// </summary>
    private async Task RemoveBoughtLinesAsync(Order order)
    {
        var cart = string.IsNullOrEmpty(order.CartId) ? null : await _cartStore.FindByIdAsync(order.CartId);

        if (cart is null)
        {
            return;
        }

        foreach (var bought in order.Lines)
        {
            // The variant matters: buying the blue mug leaves the red one in the cart.
            var line = cart.Lines.FirstOrDefault(candidate =>
                candidate.ContentItemId == bought.ContentItemId &&
                string.Equals(candidate.PriceId, bought.PriceId, StringComparison.Ordinal) &&
                string.Equals(candidate.VariantId, bought.VariantId, StringComparison.Ordinal));

            if (line is null)
            {
                continue;
            }

            line.Quantity -= bought.Quantity;

            if (line.Quantity <= 0)
            {
                cart.Lines.Remove(line);
            }
        }

        if (cart.Lines.Count == 0)
        {
            await _cartStore.DeleteAsync(cart);

            return;
        }

        cart.ModifiedUtc = _clock.UtcNow;

        await _cartStore.UpdateAsync(cart);
    }

    // Whether the order takes no payment any more. Money this checkout collected for it is then recorded for a refund.
    private async Task<bool> TakesNoPaymentAsync(CheckoutSession session, Order order)
    {
        if (order.Status == OrderStatus.Paid)
        {
            // Paid through another checkout of the same order, such as a second tab of its pay link that got past the
            // payment hold: this money paid for nothing the order still owed, so it is put in front of the store to refund.
            if (!string.Equals(order.CheckoutSessionId, session.SessionId, StringComparison.Ordinal))
            {
                await RecordNotAppliedAsync(session, order, "had already been paid through another checkout");
            }

            return true;
        }

        // The store canceled the order while this payment was on its way. The order stays canceled, since what it sold was
        // let go, and the money is put in front of the store to refund.
        if (OrderPayability.IsClosed(order))
        {
            await RecordNotAppliedAsync(session, order, "had been canceled");

            return true;
        }

        return false;
    }

    // Money a checkout collected for an order that takes none, already paid through another one or canceled: never kept
    // silently, it is recorded for the store to refund or apply by hand. A promise to pay later collected nothing, so it is
    // not counted. Returns whether everything there was to record is recorded.
    private async Task<bool> RecordNotAppliedAsync(CheckoutSession session, Order order, string why, CancellationToken cancellationToken = default)
    {
        if (_paymentAttempts is null || _paymentIssues is null)
        {
            _logger.LogWarning("Checkout session '{SessionId}' paid for order '{OrderId}', which {Reason}; the payment may need to be refunded.", session.SessionId, session.ReferenceId, why);

            return false;
        }

        var collected = (await _paymentAttempts.GetBySessionAsync(session.SessionId, cancellationToken))
            .Where(attempt => attempt.State == PaymentAttemptState.Succeeded &&
                _paymentProviderResolver.GetProvider(attempt.ProviderKey)?.Capabilities?.DefersPayment != true)
            .ToList();

        var credited = (order?.Refunds ?? [])
            .Where(refund => refund.RefundId?.StartsWith(OrderConstants.StoreCreditRefundPrefix, StringComparison.Ordinal) == true)
            .Sum(refund => refund.Amount);

        // The page of the order still refunds the checkout the order names, and knows what was given back since, store credit
        // included. An order the store sent to be paid goes back to a draft that names none.
        var isTheOrders = string.Equals(order?.CheckoutSessionId, session.SessionId, StringComparison.Ordinal) && !ReturnsToDraft(order);

        var recorded = true;

        // One issue per payment, each with its own amount and reference, so staff refund each charge where it was taken.
        foreach (var attempt in collected)
        {
            // Staff were told already, when its refund was turned down.
            if (attempt.ReportedIssues?.Contains(PaymentIssueKinds.RefundFailed) == true)
            {
                continue;
            }

            var refunds = await GetRefundsAsync(attempt, cancellationToken);

            // A refund made here names the payment it gives back: another sale can have the same transaction id, such as a
            // counter card's approval code. It counts once the money is back, or waits for staff to give it back by hand.
            var ownRefunds = refunds.Where(refund => string.Equals(refund.OriginalAttemptId, attempt.ItemId, StringComparison.Ordinal)).ToList();

            // A checkout that failed asked for its payments back then, and listed one it couldn't ask for. One without a
            // transaction, or whose refund was turned down since, is named nowhere yet.
            if (session.Status == CheckoutSessionStatus.Failed && !string.IsNullOrEmpty(attempt.TransactionId) &&
                !ownRefunds.Exists(refund => refund.Status is RefundStatus.Failed or RefundStatus.Canceled))
            {
                continue;
            }

            var returned = ownRefunds.Where(refund => refund.Status is RefundStatus.Succeeded or RefundStatus.PendingManualReview).Sum(refund => refund.RefundGrossAmount);
            var amount = attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount - returned;
            var currency = attempt.Currency ?? session.Currency;

            if (amount <= 0m)
            {
                continue;
            }

            // The order's page takes off every refund with the payment's transaction id, whichever payment it was for, so then it
            // may have nothing to refund.
            var otherRefunds = refunds.Except(ownRefunds).Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled)).ToList();
            var instruction = isTheOrders && !string.IsNullOrEmpty(attempt.TransactionId) && otherRefunds.Count == 0
                ? "Refund this payment from the order's page"
                : "Refund this payment";
            var message = $"{instruction}, or apply it by hand: order {order?.OrderNumber ?? session.ReferenceId} {why}, so this payment was not applied to it.";

            // The provider hasn't confirmed it, so it can still fail.
            if (ownRefunds.Exists(refund => refund.Status is RefundStatus.Requested or RefundStatus.Pending))
            {
                message += " A refund of it is still open under Refunds: look at that one first, and give back only what it doesn't.";
            }

            // One made at the provider can be a refunded total, which overlaps the refunds made here by an unknown amount.
            if (otherRefunds.Exists(refund => string.IsNullOrEmpty(refund.OriginalAttemptId)))
            {
                message += " The payment provider reported a refund of it that wasn't made here: check there how much is left.";
            }

            // It refunds no payment and doesn't say which one it was for, so whoever refunds this one is told.
            if (credited > 0m)
            {
                message += $" {currency} {CurrencyScale.Format(credited, currency)} was given back for this order as store credit: take that into account.";
            }

            // Only its provider knows whether a payment was a promise to pay later.
            if (_paymentProviderResolver.GetProvider(attempt.ProviderKey) is null)
            {
                message += " The payment method is turned off now, so check first whether the money was taken: it may have been a promise to pay later.";
            }

            _logger.LogWarning("Checkout session '{SessionId}' collected {Amount} for order '{OrderId}', which {Reason}; it is recorded for a refund.", session.SessionId, amount, session.ReferenceId, why);

            recorded &= await _paymentIssues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.PaymentNotApplied,
                Message = message,
                ReferenceType = "CheckoutSession",
                ReferenceId = session.SessionId,
                ProviderKey = attempt.ProviderKey,
                ProviderReference = attempt.TransactionId ?? attempt.ProviderReference,
                Amount = amount,
                Currency = currency,
            }, cancellationToken);
        }

        return recorded;
    }

    private async Task<List<PaymentRefund>> GetRefundsAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
        => _paymentRefunds is null || string.IsNullOrEmpty(attempt.TransactionId)
            ? []
            : [.. await _paymentRefunds.GetByOriginalTransactionAsync(attempt.TransactionId, cancellationToken)];

    private static string Prefer(string value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static bool IsOrder(CheckoutSession session)
        => string.Equals(session?.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal);

    /// <summary>
    /// The billing line of an order bump, as the order's lines are billed.
    /// </summary>
    public static BillingItem ToBillingItem(CheckoutOrderBump bump)
        => ToBillingItem(new OrderLine
        {
            LineId = CheckoutOrderBump.BillingItemId,
            ContentItemId = bump.ContentItemId,
            Title = bump.Title,
            Sku = bump.Sku,
            Quantity = 1,
            UnitPrice = bump.UnitPrice,
            LineTotal = bump.UnitPrice,
            ProductType = bump.ProductType,
            ExcludeFromTax = bump.ExcludeFromTax,
            TaxCategoryCode = bump.TaxCategoryCode,
            TaxClassificationCode = bump.TaxClassificationCode,
            CategoryIds = bump.CategoryIds ?? [],
        });

    private static BillingItem ToBillingItem(OrderLine line)
        => new()
        {
            ItemId = line.LineId,
            Description = OrderLineText.Describe(line),
            Amount = line.UnitPrice,
            Quantity = line.Quantity,

            // A price staff agreed, such as on a quote, is the price: promotions don't come off it too.
            ExcludeFromDiscounts = line.QuotedUnitPrice is not null || line.ExcludeFromDiscounts,
            PriceId = line.PriceId,
            Sku = line.Sku,
            // A product that isn't taxable is sold with no tax, whatever its category.
            ExcludeFromTax = line.ExcludeFromTax,
            TaxCategoryCode = line.TaxCategoryCode,
            TaxClassificationCode = line.TaxClassificationCode,
            ProductId = line.ContentItemId,
            CategoryIds = line.CategoryIds,
            TaxableKind = line.ProductType switch
            {
                ProductType.Service => TaxableItemKind.Service,
                ProductType.Digital => TaxableItemKind.Digital,
                ProductType.Good => TaxableItemKind.Physical,
                _ => null,
            },
        };
}
