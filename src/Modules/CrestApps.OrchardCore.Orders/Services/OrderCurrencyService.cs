using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Looks after the orders stored before orders kept their currency. A paid one gets that of its payments. An unpaid one gets the
/// store's, in which such orders were always billed, unless something on record names another: then that one, when the products
/// it was priced from prove it. It never writes a guess: an order for which that leaves a doubt has no currency, can't be paid,
/// and is listed under Commerce › Payment issues for staff.
/// </summary>
public sealed class OrderCurrencyService
{
    private readonly IPaymentAttemptStore _attempts;
    private readonly ICheckoutSessionStore _checkouts;
    private readonly OrderLineCurrencies _lines;
    private readonly ISiteService _siteService;
    private readonly ITimelineService _timeline;
    private readonly IOrderStore _orders;

    // Lazy, since a module that sends orders as documents needs the checkouts, and their payment gate needs this.
    private readonly Lazy<IEnumerable<IOrderDocumentSender>> _documentSenders;
    private readonly IClock _clock;
    private readonly OrderCurrencyIssues _issues;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderCurrencyService"/> class.
    /// </summary>
    /// <param name="attempts">The payments of an order, each with the currency it was made in.</param>
    /// <param name="checkouts">The checkouts, for the currency an order's gift cards and cash were taken in.</param>
    /// <param name="lines">Reads the currencies the products of an order name.</param>
    /// <param name="siteService">The site service, for the currency a checkout of the store bills.</param>
    /// <param name="timeline">The timeline, for the note on an order that got its currency.</param>
    /// <param name="orders">The orders. The store never saves one over a copy saved since it was read.</param>
    /// <param name="documentSenders">The modules that send orders as documents of theirs, for the currency of those.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="issues">Lists for staff the orders that need them.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrderCurrencyService(
        IPaymentAttemptStore attempts,
        ICheckoutSessionStore checkouts,
        OrderLineCurrencies lines,
        ISiteService siteService,
        ITimelineService timeline,
        IOrderStore orders,
        Lazy<IEnumerable<IOrderDocumentSender>> documentSenders,
        IClock clock,
        OrderCurrencyIssues issues,
        ILogger<OrderCurrencyService> logger,
        IStringLocalizer<OrderCurrencyService> stringLocalizer)
    {
        _attempts = attempts;
        _checkouts = checkouts;
        _lines = lines;
        _siteService = siteService;
        _timeline = timeline;
        _orders = orders;
        _documentSenders = documentSenders;
        _clock = clock;
        _issues = issues;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns whether an order that isn't paid waits for staff to check it, since it has no currency: its buyer can't pay it,
    /// and it can't be sent. Everything that holds such an order asks here. Return <see langword="false"/> to let it be paid in
    /// the store's currency instead, which charges its amounts as the same number of it. It's still listed for staff then.
    /// </summary>
    /// <param name="order">The order.</param>
    public static bool IsOnHold(Order order)
        => string.IsNullOrEmpty(order?.Currency);

    /// <summary>
    /// Returns whether a payment for the order may begin in the checkout: the order has a currency, or one on record that it gets
    /// when its buyer pays, and the checkout bills it.
    /// Where money may have been taken already, it's finished: a payment in flight, and a register sale the buyer handed cash
    /// or a gift card over for. One the buyer only opened isn't that. If they confirm it at the provider after all, completing
    /// the checkout asks nothing here.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="checkout">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<bool> CanPayThroughAsync(Order order, CheckoutSession checkout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(checkout);

        var invoice = checkout.TryGet<CheckoutInvoice>(out var built) ? built : null;
        var billed = GetBilledCurrency(checkout);

        // Before the update reached the order, the one it gets as soon as its buyer pays.
        var currency = string.IsNullOrEmpty(order.Currency) && order.PaidUtc is null ? (await FindUnpaidCurrencyAsync(order, cancellationToken)).Currency : order.Currency;

        return (string.IsNullOrEmpty(currency) ? !IsOnHold(order) : string.IsNullOrEmpty(billed) || IsSame(billed, currency)) ||
            (OrderChannels.IsCounterSale(order) && (invoice?.Tenders ?? []).Any(tender => tender.Amount > 0m)) ||
            (await _attempts.GetBySessionAsync(checkout.SessionId, cancellationToken) ?? []).Any(attempt => attempt.IsInFlight());
    }

    /// <summary>
    /// Returns the currency a checkout bills, or the one it was opened in when it has no invoice yet.
    /// </summary>
    /// <param name="checkout">The checkout.</param>
    public static string GetBilledCurrency(CheckoutSession checkout)
        => checkout.TryGet<CheckoutInvoice>(out var invoice) && !string.IsNullOrEmpty(invoice.Currency) ? invoice.Currency : checkout.Currency;

    /// <summary>
    /// Returns whether an order that isn't paid can be paid as far as its currency goes, without changing it: it isn't on hold,
    /// or its currency is on record and it gets it as soon as its buyer pays, such as before the update reached it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<bool> CanPayAsync(Order order, CancellationToken cancellationToken = default)
        => !IsOnHold(order) || (order is { PaidUtc: null } && (await FindUnpaidCurrencyAsync(order, cancellationToken)).Currency is not null);

    /// <summary>
    /// Gives an order that isn't paid its currency when it's on record, and saves it, so nobody waits for the update to reach
    /// the order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the order isn't on hold.</returns>
    public async Task<bool> EnsureAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (await TryFillAsync(order, cancellationToken))
        {
            await _orders.UpdateAsync(order, cancellationToken);
        }

        return !IsOnHold(order);
    }

    /// <summary>
    /// Gives an order stored without a currency the one on record, with a note on the order that says where it came from. The
    /// caller saves the order. A paid order is listed for staff when its payments don't tell its currency, or tell another one
    /// than its products were priced in.
    /// </summary>
    /// <param name="order">The order. One that has a currency is left as it is.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the order has a currency now.</returns>
    public async Task<bool> TryFillAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!string.IsNullOrEmpty(order.Currency))
        {
            return false;
        }

        return order.PaidUtc is null
            ? await TryFillUnpaidAsync(order, cancellationToken)
            : await TryFillPaidAsync(order, cancellationToken);
    }

    /// <summary>
    /// Puts a paid order in the currency it was charged in, when that isn't the one it's in, and lists it for staff: a buyer
    /// can finish a payment they opened before the update gave the order its currency. The caller saves the order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task FollowPaymentAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (await GetChargedCurrenciesAsync(order, cancellationToken) is not [var charged] || IsSame(charged, order.Currency))
        {
            return;
        }

        var previous = order.Currency;

        await FillAsync(order, charged, S["This order was in {0}, but its buyer paid it in {1}, on a page opened before.", previous, charged], IdGenerator.GenerateId(), cancellationToken);
        await _issues.ReportChargedInAnotherAsync(order, charged, previous, cancellationToken);
    }

    /// <summary>
    /// Returns whether a payment of the order may take the money without its buyer doing anything more, whichever checkout it
    /// was made in. The order gets its currency from that payment, so nobody has to check it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<bool> IsBeingPaidAsync(Order order, CancellationToken cancellationToken = default)
        => (await GetPaymentsAsync(order, cancellationToken)).Any(attempt => attempt.IsInFlight());

    /// <summary>
    /// Lists an order on hold for staff when its buyer was sent it, or is paying it. Staff aren't handed every other old draft:
    /// one of those is listed when its buyer tries to pay it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task ListWaitedForAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (order is { PaidUtc: null, Invoice: { } invoice } && IsOnHold(order) && !OrderChannels.IsCounterSale(order) &&
            QuoteService.CanPay(order, _clock.UtcNow) &&
            (order.Status == OrderStatus.AwaitingPayment || (order.Status == OrderStatus.Draft && invoice.SentUtc is not null)))
        {
            await _issues.ReportUnpayableAsync(order, await IsBeingPaidAsync(order, cancellationToken), cancellationToken);
        }
    }

    // The currency of the document another module made for the order, such as an invoice, or null when there is none.
    private Task<string> GetDocumentCurrencyAsync(Order order, CancellationToken cancellationToken)
        => OrderDocumentLinks.GetCurrencyAsync(_documentSenders.Value, order, cancellationToken);

    private async Task<bool> TryFillPaidAsync(Order order, CancellationToken cancellationToken)
    {
        var charged = await GetChargedCurrenciesAsync(order, cancellationToken);

        if (charged.Count != 1)
        {
            // Nothing was charged for an order that came to zero, so its currency changes nothing.
            if (order.Total != 0m)
            {
                await _issues.ReportPaymentsAsync(order, charged, cancellationToken);
            }

            return false;
        }

        await FillAsync(order, charged[0], S["This order was stored without a currency. It's in {0}, the currency of its payment.", charged[0]], order.ItemId, cancellationToken);

        if ((await _lines.ReadAsync(order)).Proven is { } priced && !IsSame(priced, charged[0]))
        {
            await _issues.ReportChargedInAnotherAsync(order, charged[0], priced, cancellationToken);
        }

        return true;
    }

    private async Task<bool> TryFillUnpaidAsync(Order order, CancellationToken cancellationToken)
    {
        var (currency, isStores) = await FindUnpaidCurrencyAsync(order, cancellationToken);

        if (currency is null)
        {
            return false;
        }

        await FillAsync(order, currency, isStores
            ? S["This order was stored without a currency. It's in {0}, the store's: it was always billed in it, and nothing on record names another.", currency]
            : S["This order was stored without a currency. It's in {0}, the currency its products were priced in.", currency], order.ItemId, cancellationToken);

        return true;
    }

    // What an unpaid order's currency is. When nothing on record names another than the store's, it's the store's, in which such
    // an order was always billed. Another one has to be proved by its lines, and nothing else may name a different one. A register
    // shows and bills its drawer's, which is the store's, whatever it rings up.
    private async Task<(string Currency, bool IsStores)> FindUnpaidCurrencyAsync(Order order, CancellationToken cancellationToken)
    {
        var store = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;
        var (named, proven) = await _lines.ReadAsync(order);

        string[] all =
        [
            .. named,
            await GetDocumentCurrencyAsync(order, cancellationToken),
            .. (await GetPaymentsAsync(order, cancellationToken)).Select(attempt => attempt.Currency),
        ];

        bool OnlyNames(string currency)
            => Array.TrueForAll(all, other => string.IsNullOrWhiteSpace(other) || IsSame(other, currency));

        if (!string.IsNullOrWhiteSpace(store) && OnlyNames(store))
        {
            return (Normalize(store), true);
        }

        return (!OrderChannels.IsCounterSale(order) && proven is not null && OnlyNames(proven) ? proven : null, false);
    }

    private async Task FillAsync(Order order, string currency, string note, string noteId, CancellationToken cancellationToken)
    {
        order.Currency = currency;

        // Brought in rather than added: nobody is told of a change nobody made, and a second run adds nothing.
        var result = await _timeline.ImportAsync(new TimelineEntry
        {
            ItemId = noteId,
            Subject = new RecordRef(OrderConstants.RecordKind, order.ItemId),
            Kind = TimelineConstants.Kinds.Event,
            Visibility = TimelineVisibility.Internal,
            Body = note,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);

        if (result.Errors.Count > 0)
        {
            _logger.LogWarning("The note about the currency of order '{OrderNumber}' couldn't be added.", order.OrderNumber);
        }

        await _issues.CloseAsync(order, actorName: null, cancellationToken);
    }

    // The currencies the money for a paid order was taken in, in the checkout that paid it: its successful payments, also one the
    // bank took back since, and what it billed when a gift card or cash paid part of it. Empty when a payment names none, which
    // settles nothing.
    private async Task<IReadOnlyList<string>> GetChargedCurrenciesAsync(Order order, CancellationToken cancellationToken)
    {
        var currencies = (await GetPaymentsAsync(order, cancellationToken))
            .Where(attempt => attempt.State is PaymentAttemptState.Succeeded or PaymentAttemptState.Returned)
            .Where(attempt => string.IsNullOrEmpty(order.CheckoutSessionId) || string.Equals(attempt.SessionId, order.CheckoutSessionId, StringComparison.Ordinal))
            .Select(attempt => attempt.Currency)
            .ToList();

        if (order.Tenders is { Count: > 0 })
        {
            currencies.Add(!string.IsNullOrEmpty(order.CheckoutSessionId) &&
                await _checkouts.GetAsync(order.CheckoutSessionId, cancellationToken) is { } checkout &&
                checkout.TryGet<CheckoutInvoice>(out var invoice) ? invoice.Currency : null);
        }

        return currencies.Exists(string.IsNullOrWhiteSpace)
            ? []
            : [.. currencies.Select(Normalize).Distinct(StringComparer.Ordinal)];
    }

    // Every payment of the order that took money or may still take it, whichever checkout made it.
    private async Task<IEnumerable<PaymentAttempt>> GetPaymentsAsync(Order order, CancellationToken cancellationToken)
        => (await _attempts.GetByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, cancellationToken) ?? [])
            .Where(attempt => attempt.State is not (PaymentAttemptState.Failed or PaymentAttemptState.Canceled));

    private static bool IsSame(string currency, string other)
        => string.Equals(currency?.Trim(), other?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string currency)
        => currency.Trim().ToUpperInvariant();
}
