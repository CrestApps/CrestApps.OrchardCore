using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// A booking's life: made from its order line, holding its dates while the order is unpaid, confirmed when it's paid,
/// then completed, a no-show, or canceled under its cancellation policy with the refund that policy gives.
/// </summary>
public sealed class BookingService
{
    // How long an unpaid order holds its dates, as long as stock is held for one.
    internal static readonly TimeSpan HoldTime = TimeSpan.FromMinutes(60);

    // How long a cancellation keeps the balance from being charged at most. Its refund asks a payment provider for every
    // payment the order was paid with, so it can take minutes; the lock is let go of as soon as the cancellation is done.
    private static readonly TimeSpan _cancellationLockExpiration = TimeSpan.FromMinutes(10);

    private readonly IBookingStore _bookings;
    private readonly IBookingBalanceStore _balances;
    private readonly BookingCapacityService _capacity;
    private readonly IContentManager _contentManager;
    private readonly IOrderStore _orders;
    private readonly IOrderService _orderService;
    private readonly BookingEmailSender _emails;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IOrderRefunder _orderRefunder;
    private readonly ITransactionManager _transactionManager;
    private readonly ITransactionCommandService _transactionCommands;
    private readonly IEnumerable<IBookingPaymentHandler> _paymentHandlers;
    private readonly BookingPricing _pricing;
    private readonly IPaymentsInFlight _paymentsInFlight;
    private readonly IDistributedLock _distributedLock;

    internal readonly IStringLocalizer S;

    public BookingService(
        IBookingStore bookings,
        IBookingBalanceStore balances,
        BookingCapacityService capacity,
        IContentManager contentManager,
        IOrderStore orders,
        IOrderService orderService,
        BookingEmailSender emails,
        IClock clock,
        ILogger<BookingService> logger,
        IStringLocalizer<BookingService> stringLocalizer,
        IOrderRefunder orderRefunder,
        ITransactionManager transactionManager,
        ITransactionCommandService transactionCommands,
        IEnumerable<IBookingPaymentHandler> paymentHandlers,
        BookingPricing pricing,
        IPaymentsInFlight paymentsInFlight = null,
        IDistributedLock distributedLock = null)
    {
        _bookings = bookings;
        _balances = balances;
        _capacity = capacity;
        _contentManager = contentManager;
        _orders = orders;
        _orderService = orderService;
        _emails = emails;
        _clock = clock;
        _logger = logger;
        _orderRefunder = orderRefunder;
        _transactionManager = transactionManager;
        _transactionCommands = transactionCommands;
        _paymentHandlers = paymentHandlers;
        _pricing = pricing;
        _paymentsInFlight = paymentsInFlight;
        _distributedLock = distributedLock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes a booking of each of the order's booking lines and holds their dates, all or none. Returns why it couldn't,
    /// or <see langword="null"/>.
    /// </summary>
    public async Task<string> BookAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var made = new List<Booking>();

        foreach (var line in order.Lines ?? [])
        {
            if (line.Details is not { } details || !details.ContainsKey(BookingsConstants.Details.Date))
            {
                continue;
            }

            var item = await _contentManager.GetPurchasedAsync(line);

            if (item?.TryGet<BookingPart>(out var part) != true)
            {
                continue;
            }

            // A booking the store confirms first is only placed as a request.
            if (part.RequestToBook && order.Quote is null)
            {
                await ReleaseAsync(made, cancellationToken);

                return S["The store confirms {0} before it's paid. Choose 'Request to book' on your cart.", line.Title];
            }

            // A time slot booked to repeat is a booking for each of its times, held all or none.
            var bookings = await NewAsync(order, line, item, part, cancellationToken);

            if (bookings.Count == 0)
            {
                await ReleaseAsync(made, cancellationToken);

                return S["{0} is no longer available then. Choose another date.", line.Title];
            }

            foreach (var booking in bookings)
            {
                if (!await _capacity.HoldAsync(booking, part, cancellationToken))
                {
                    await ReleaseAsync(made, cancellationToken);

                    return bookings.Count > 1
                        ? S["{0} is no longer available on {1}. Choose another time, or end the series before then.", line.Title, BookingEmailSender.ToLocal(booking.StartsUtc, await _capacity.GetTimeZoneAsync()).ToString("f", System.Globalization.CultureInfo.CurrentCulture)]
                        : S["{0} is no longer available then. Choose another date.", line.Title];
                }

                made.Add(booking);
            }
        }

        foreach (var booking in made)
        {
            await _bookings.CreateAsync(booking, cancellationToken);
        }

        return null;
    }

    /// <summary>
    /// Confirms an order's bookings once it's paid: their dates are taken, the buyer is told, and the payment handlers hear
    /// about the payment. Only bookings not confirmed yet are confirmed, so an order reported paid again changes nothing and
    /// reports no payment twice.
    /// </summary>
    public Task ConfirmPaidAsync(Order order, CancellationToken cancellationToken = default)
        => ConfirmPaidAsync(order, reportOversold: null, cancellationToken);

    /// <summary>
    /// Confirms an order's bookings once it's paid, and reports each one booked over capacity, because it was paid after
    /// its hold ran out and its dates filled up since, through <paramref name="reportOversold"/> so staff are told.
    /// </summary>
    /// <param name="order">The paid order.</param>
    /// <param name="reportOversold">Takes what was booked over capacity, for staff; without it, the order gets a note.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task ConfirmPaidAsync(Order order, Action<string> reportOversold, CancellationToken cancellationToken = default)
    {
        var bookings = (await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
            .Where(booking => booking.Status is BookingStatus.Held or BookingStatus.Requested or BookingStatus.Expired)
            .ToList();

        if (bookings.Count == 0)
        {
            return;
        }

        var now = _clock.UtcNow;
        var confirmed = new List<Booking>();

        foreach (var booking in bookings)
        {
            // An order paid after its hold ran out takes its dates again; if they've gone since, the buyer paid, so it's
            // still booked, its seats count as taken, and staff are told so they can refund the buyer or make room.
            var overCapacity = false;

            if (booking.Status == BookingStatus.Expired)
            {
                var item = await _contentManager.GetAsync(booking.ContentItemId, VersionOptions.Published);

                overCapacity = item?.TryGet<BookingPart>(out var part) != true || !await _capacity.HoldAsync(booking, part, cancellationToken);
            }

            if (overCapacity)
            {
                await _capacity.SellOverCapacityAsync(booking, cancellationToken);

                if (reportOversold is null)
                {
                    _logger.LogWarning("Order '{OrderNumber}' was paid after its hold on '{Title}' ended, and those dates are full now. It's booked over capacity.", order.OrderNumber, booking.Title);
                    await _orderService.AddNoteAsync(order, S["{0} was paid after its hold ended, and its dates are full now. It's booked over capacity.", booking.Title], OrderNoteKind.Event, authorName: null, cancellationToken);
                }
                else
                {
                    reportOversold(S["{0} ({1} places), whose dates are full", booking.Title, booking.Seats]);
                }
            }
            else
            {
                await _capacity.CommitAsync(booking, cancellationToken);
            }

            booking.Status = BookingStatus.Confirmed;
            booking.HoldExpiresUtc = null;
            booking.ConfirmedUtc = now;
            booking.ModifiedUtc = now;
            booking.CustomerName = order.CustomerName ?? booking.CustomerName;
            booking.CustomerEmail = order.CustomerEmail ?? booking.CustomerEmail;
            booking.UserId = order.UserId ?? booking.UserId;

            await _bookings.UpdateAsync(booking, cancellationToken);
            confirmed.Add(booking);
        }

        var balance = await _balances.FindByOrderAsync(order.ItemId, cancellationToken);

        await _emails.SendConfirmedAsync(order, bookings, balance, await _capacity.GetTimeZoneAsync(), cancellationToken);

        // What the balance put on the ledger is owed later, so it wasn't paid now.
        var deferred = (order.Tenders ?? []).Where(tender => tender.ProviderKey == BookingsConstants.BalanceTenderKey).Sum(tender => tender.Amount);
        var context = new BookingPaymentContext
        {
            Bookings = confirmed,
            OrderId = order.ItemId,
            OrderNumber = order.OrderNumber,
            PaymentKind = deferred > 0m || balance is not null ? BookingPaymentKind.Deposit : BookingPaymentKind.FullPayment,
            Amount = Money.Round(Math.Max(0m, (order.Total ?? order.Subtotal) - deferred), order.Currency),
            Currency = order.Currency,
            Reference = order.CheckoutSessionId,
        };

        await _paymentHandlers.InvokeAsync((handler, paymentContext) => handler.PaymentReceivedAsync(paymentContext, cancellationToken), context, _logger);
    }

    /// <summary>
    /// Tells the payment handlers about a refund just recorded on an order, for its bookings that were confirmed. A refund
    /// is recorded on its order once, so it's reported once.
    /// </summary>
    /// <param name="order">The order the refund was recorded on.</param>
    /// <param name="refund">The refund.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task ReportRefundAsync(Order order, OrderRefund refund, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(refund);

        if (refund.Amount <= 0m)
        {
            return;
        }

        // Only bookings that were paid for: an order refunded before its bookings were confirmed paid nothing for them.
        var bookings = (await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
            .Where(booking => booking.ConfirmedUtc.HasValue)
            .ToList();

        if (bookings.Count == 0)
        {
            return;
        }

        var context = new BookingPaymentContext
        {
            Bookings = bookings,
            OrderId = order.ItemId,
            OrderNumber = order.OrderNumber,
            Amount = refund.Amount,
            Currency = refund.Currency ?? order.Currency,
            Reason = refund.Reason,
            Reference = refund.RefundId,
        };

        await _paymentHandlers.InvokeAsync((handler, paymentContext) => handler.RefundedAsync(paymentContext, cancellationToken), context, _logger);
    }

    /// <summary>
    /// Gives back the dates of an order's bookings that aren't done, when the order is canceled or its lines change.
    /// </summary>
    public async Task ReleaseOrderAsync(Order order, BookingStatus status, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        foreach (var booking in await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
        {
            if (booking.Status is not (BookingStatus.Held or BookingStatus.Requested or BookingStatus.Confirmed))
            {
                continue;
            }

            await _capacity.ReleaseAsync(booking, sold: booking.Status == BookingStatus.Confirmed, cancellationToken);

            booking.Status = status;
            booking.HoldExpiresUtc = null;
            booking.ModifiedUtc = now;

            if (status == BookingStatus.Canceled)
            {
                booking.CanceledUtc = now;
            }

            await _bookings.UpdateAsync(booking, cancellationToken);
        }
    }

    /// <summary>
    /// Removes an order's bookings that were only held, so its changed lines can be booked again.
    /// </summary>
    public async Task RebookAsync(Order order, Action<string> refuse, CancellationToken cancellationToken = default)
    {
        foreach (var booking in await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
        {
            if (booking.Status is BookingStatus.Held or BookingStatus.Requested)
            {
                // Places it took from a waitlist offer that is still open stay the person's, for the order booked again.
                await _capacity.ReturnHoldAsync(booking, cancellationToken);
                await _bookings.DeleteAsync(booking, cancellationToken);
            }
        }

        if (await BookAsync(order, cancellationToken) is { } problem)
        {
            refuse(problem);
        }
    }

    /// <summary>
    /// Keeps an order's dates held while it's being paid for: a hold still in place lasts another hold time, and a booking
    /// whose hold ran out takes its dates again. Returns why the payment can't start, when the dates of a booking whose
    /// hold ran out are full now, or <see langword="null"/>.
    /// </summary>
    /// <param name="order">The order about to be paid.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The problem, for the buyer, or <see langword="null"/>.</returns>
    public async Task<string> RenewHoldsAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var now = _clock.UtcNow;
        var expires = now.Add(HoldTime);
        var full = new List<string>();
        var heldAgain = new List<Booking>();

        foreach (var booking in await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
        {
            if (booking.Status == BookingStatus.Held)
            {
                // Still held, even if its time is up and the dates weren't given back yet: its seats are still counted
                // as held, so it lasts for the payment. The sweep giving them back at the same time fails one of the two
                // saves, as bookings are concurrency-checked.
                if (booking.HoldExpiresUtc is { } holdEnds && holdEnds < expires)
                {
                    booking.HoldExpiresUtc = expires;
                    booking.ModifiedUtc = now;
                    await _bookings.UpdateAsync(booking, cancellationToken);
                }

                continue;
            }

            if (booking.Status != BookingStatus.Expired)
            {
                continue;
            }

            var item = await _contentManager.GetAsync(booking.ContentItemId, VersionOptions.Published);

            if (item?.TryGet<BookingPart>(out var part) != true || !await _capacity.HoldAsync(booking, part, cancellationToken))
            {
                full.Add(booking.Title);

                continue;
            }

            booking.Status = BookingStatus.Held;
            booking.HoldExpiresUtc = expires;
            booking.ModifiedUtc = now;
            await _bookings.UpdateAsync(booking, cancellationToken);
            heldAgain.Add(booking);
        }

        if (full.Count == 0)
        {
            return null;
        }

        // All or none: the payment won't start, so the dates taken again for it are given back.
        foreach (var booking in heldAgain)
        {
            await _capacity.ReleaseAsync(booking, sold: false, cancellationToken);

            booking.Status = BookingStatus.Expired;
            booking.HoldExpiresUtc = null;
            booking.ModifiedUtc = now;
            await _bookings.UpdateAsync(booking, cancellationToken);
        }

        return S["The time we held {0} for ran out, and those dates are full now. You weren't charged.", string.Join(", ", full.Distinct(StringComparer.Ordinal))];
    }

    /// <summary>
    /// Gives back the dates of unpaid orders whose hold ran out.
    /// </summary>
    public async Task<int> ReleaseExpiredAsync(int take, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var expired = await _bookings.ListExpiredHoldsAsync(now, take, cancellationToken);

        foreach (var booking in expired)
        {
            await _capacity.ReleaseAsync(booking, sold: false, cancellationToken);

            booking.Status = BookingStatus.Expired;
            booking.HoldExpiresUtc = null;
            booking.ModifiedUtc = now;

            await _bookings.UpdateAsync(booking, cancellationToken);
        }

        // A request whose quote was turned down, or ran out, gives its dates back too.
        foreach (var booking in await _bookings.ListRequestedAsync(take, cancellationToken))
        {
            var order = await _orders.FindByIdAsync(booking.OrderId, cancellationToken);

            if (order is null ||
                order.Status == OrderStatus.Canceled ||
                order.Quote is { Status: OrderQuoteStatus.Declined } ||
                order.Quote is { ExpiresUtc: { } expires } && expires < now && order.Status != OrderStatus.Paid)
            {
                await _capacity.ReleaseAsync(booking, sold: false, cancellationToken);

                booking.Status = BookingStatus.Expired;
                booking.ModifiedUtc = now;

                await _bookings.UpdateAsync(booking, cancellationToken);
            }
        }

        return expired.Count;
    }

    /// <summary>
    /// Marks a confirmed booking as done: completed, or a no-show.
    /// </summary>
    public async Task<bool> FinishAsync(Booking booking, bool noShow, string actorName, CancellationToken cancellationToken = default)
    {
        if (booking?.Status != BookingStatus.Confirmed)
        {
            return false;
        }

        var now = _clock.UtcNow;

        booking.Status = noShow ? BookingStatus.NoShow : BookingStatus.Completed;
        booking.CompletedUtc = now;
        booking.ModifiedUtc = now;

        await _bookings.UpdateAsync(booking, cancellationToken);

        if (await _orders.FindByIdAsync(booking.OrderId, cancellationToken) is { } order)
        {
            await _orderService.AddNoteAsync(order, noShow ? S["{0}: marked as a no-show.", booking.Title] : S["{0}: completed.", booking.Title], OrderNoteKind.Event, actorName, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Works out what canceling a booking now gives back under its policy: the fee's percent, what was paid toward it
    /// and the refund.
    /// </summary>
    public async Task<BookingCancellationQuote> QuoteCancellationAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        return await QuoteCancellationAsync([booking], cancellationToken);
    }

    /// <summary>
    /// Works out what canceling bookings of one order together now gives back under their policy, such as the rest of a
    /// series: each one's fee on its own date, and their refunds added up. The days before and the fee's percent are the
    /// first one's.
    /// </summary>
    public async Task<BookingCancellationQuote> QuoteCancellationAsync(IReadOnlyList<Booking> bookings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookings);

        if (bookings.Count == 0)
        {
            return new BookingCancellationQuote(0, 0m, 0m, 0m);
        }

        var first = bookings.MinBy(booking => booking.StartsUtc);
        var order = await _orders.FindByIdAsync(first.OrderId, cancellationToken);
        var timeZone = await _capacity.GetTimeZoneAsync();
        var today = DateOnly.FromDateTime(BookingEmailSender.ToLocal(_clock.UtcNow, timeZone));

        // What was paid for the order, and what of it can still be refunded.
        var originallyPaid = 0m;
        var paidNow = 0m;
        var orderTotal = 0m;

        if (order is not null)
        {
            var (orderRefundable, _) = await _orderRefunder.GetMoneyAsync(order, cancellationToken);

            // What the balance put on the ledger counts as refundable, since it can be let go of, but it was never paid.
            var deferred = (order.Tenders ?? []).Where(tender => tender.ProviderKey == BookingsConstants.BalanceTenderKey).Sum(tender => tender.Amount);

            paidNow = Math.Max(0m, orderRefundable - deferred);

            // A booking's share is of what was paid before any of the order's bookings was refunded, so canceling the times
            // of a series one by one gives each the same share.
            originallyPaid = paidNow + order.RefundedAmount;
            orderTotal = order.Total ?? order.Subtotal;
        }

        var paid = 0m;
        var refund = 0m;

        foreach (var booking in bookings)
        {
            var start = DateOnly.FromDateTime(BookingEmailSender.ToLocal(booking.StartsUtc, timeZone));
            var feePercent = BookingSchedule.GetCancellationFeePercent(booking.CancellationTiers, start.DayNumber - today.DayNumber);
            var share = order is null
                ? 0m
                : orderTotal > 0m
                    ? Money.Round(originallyPaid * Math.Min(1m, booking.Total / orderTotal), booking.Currency)
                    : originallyPaid;

            // Never more than can still be refunded for the order.
            share = Math.Min(share, Math.Max(0m, paidNow - paid));
            paid += share;
            refund += BookingSchedule.GetRefund(booking.Total, share, feePercent, booking.Currency);
        }

        var firstStart = DateOnly.FromDateTime(BookingEmailSender.ToLocal(first.StartsUtc, timeZone));
        var daysBefore = firstStart.DayNumber - today.DayNumber;

        return new BookingCancellationQuote(daysBefore, BookingSchedule.GetCancellationFeePercent(first.CancellationTiers, daysBefore), paid, refund);
    }

    /// <summary>
    /// Lists the times of the series a booking is one of, the earliest first, or only the booking when it doesn't repeat.
    /// </summary>
    public async Task<IReadOnlyList<Booking>> ListSeriesAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        if (string.IsNullOrEmpty(booking.SeriesId))
        {
            return [booking];
        }

        return [.. (await _bookings.ListByOrderAsync(booking.OrderId, cancellationToken))
            .Where(candidate => string.Equals(candidate.SeriesId, booking.SeriesId, StringComparison.Ordinal))
            .OrderBy(candidate => candidate.StartsUtc)];
    }

    /// <summary>
    /// Lists the times of a booking's series that can still be canceled from it on: the booking itself and the later ones.
    /// </summary>
    public async Task<IReadOnlyList<Booking>> ListRestOfSeriesAsync(Booking booking, CancellationToken cancellationToken = default)
        => [.. (await ListSeriesAsync(booking, cancellationToken))
            .Where(candidate => candidate.StartsUtc >= booking.StartsUtc && IsCancelable(candidate))];

    /// <summary>
    /// Whether a payment of the balance a booking still owes is being processed. The booking can't be canceled until it clears
    /// or fails: money on its way can't be stopped, and would pay a balance that was let go of.
    /// </summary>
    public async Task<bool> IsBalanceBeingPaidAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        return _paymentsInFlight is not null &&
            await FindOwedTransactionIdAsync(booking, cancellationToken) is { } transactionId &&
            await _paymentsInFlight.FindAsync(transactionId, cancellationToken) is not null;
    }

    /// <summary>
    /// Cancels a booking: refunds what its policy gives back (or <paramref name="refund"/>, when staff choose another
    /// amount), lets go of what's still owed on it, gives its dates back, and tells the buyer. A booking that is one time of a
    /// series is canceled alone; the rest of the series stays booked. When only part of the refund went back, the booking is
    /// canceled and the errors say why the refund stopped.
    /// </summary>
    public Task<(bool Succeeded, IReadOnlyList<string> Errors)> CancelAsync(Booking booking, decimal? refund, string reason, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        return CancelAsync([booking], refund, reason, actorName, cancellationToken);
    }

    /// <summary>
    /// Cancels the rest of a series from one of its times on: that time and every later one that is still booked, with one
    /// refund of what their policy gives back (or <paramref name="refund"/>), one note on the order and one message to the
    /// buyer. The times before it stay as they are.
    /// </summary>
    public async Task<(bool Succeeded, IReadOnlyList<string> Errors)> CancelRestOfSeriesAsync(Booking booking, decimal? refund, string reason, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        if (!IsCancelable(booking))
        {
            return (false, [S["This booking can't be canceled any more."]]);
        }

        return await CancelAsync(await ListRestOfSeriesAsync(booking, cancellationToken), refund, reason, actorName, cancellationToken);
    }

    private async Task<(bool Succeeded, IReadOnlyList<string> Errors)> CancelAsync(IReadOnlyList<Booking> bookings, decimal? refund, string reason, string actorName, CancellationToken cancellationToken)
    {
        if (bookings.Count == 0 || bookings.Any(booking => !IsCancelable(booking)))
        {
            return (false, [S["This booking can't be canceled any more."]]);
        }

        var first = bookings.MinBy(booking => booking.StartsUtc);

        // The lock a charge is made under, kept until what is owed was let go of: a charge that is about to be sent isn't in
        // flight yet, and one that starts while the refund is made would pay a balance that is waived a moment later.
        var (locker, locked) = await LockBalanceAsync(first, cancellationToken);

        await using var _ = locker;

        // Both are checked before anything is given back, so nothing is changed.
        if (!locked)
        {
            return (false, [S["This booking's balance is in use right now, so the booking can't be canceled. Try again in a moment."]]);
        }

        if (await IsBalanceBeingPaidAsync(first, cancellationToken))
        {
            return (false, [S["A payment of this booking's balance is still being processed, so the booking can't be canceled yet. Wait until the payment clears or fails."]]);
        }

        var order = await _orders.FindByIdAsync(first.OrderId, cancellationToken);
        var quote = await QuoteCancellationAsync(bookings, cancellationToken);
        var amount = Math.Clamp(refund ?? quote.Refund, 0m, quote.Paid);
        var refunded = 0m;
        IReadOnlyList<string> refundErrors = [];
        var label = bookings.Count > 1 ? S["{0}, {1} times", first.Title, bookings.Count].Value : first.Title;

        if (order is not null && amount > 0m)
        {
            var (done, errors) = await _orderRefunder.RefundAsync(order, amount, string.IsNullOrWhiteSpace(reason) ? S["{0} canceled", label].Value : reason, actorName, cancellationToken);

            if (errors.Count > 0 && done <= 0m)
            {
                return (false, errors);
            }

            // Part of it went back before the refund stopped: the booking is still canceled, and staff are told why the rest
            // wasn't refunded.
            refunded = done;
            refundErrors = errors;

            // The refund is on the order as it is now: saving the copy read before it, as the note below does, would drop it.
            order = await _orders.FindByIdAsync(order.ItemId, cancellationToken) ?? order;

            // A refund commits what it changed, which detaches what was read before it: the bookings are read again, so
            // they're updated rather than stored twice.
            var reread = new List<Booking>();

            foreach (var booking in bookings)
            {
                reread.Add(await _bookings.FindByIdAsync(booking.ItemId, cancellationToken) ?? booking);
            }

            bookings = reread;
            first = bookings.MinBy(booking => booking.StartsUtc);
        }

        // What's still owed on them isn't any more: all of it when nothing else on the order is still booked, otherwise
        // their part of it.
        if (order is not null)
        {
            await ReduceBalanceAsync(order, bookings, S["The booking was canceled."].Value, cancellationToken);
        }

        var now = _clock.UtcNow;
        var paidLeft = refunded;
        var timeZone = await _capacity.GetTimeZoneAsync();
        var today = DateOnly.FromDateTime(BookingEmailSender.ToLocal(now, timeZone));
        var canceledTotal = bookings.Sum(booking => booking.Total);

        for (var index = 0; index < bookings.Count; index++)
        {
            var booking = bookings[index];

            await _capacity.ReleaseAsync(booking, sold: booking.Status == BookingStatus.Confirmed, cancellationToken);

            var start = DateOnly.FromDateTime(BookingEmailSender.ToLocal(booking.StartsUtc, timeZone));
            var feePercent = BookingSchedule.GetCancellationFeePercent(booking.CancellationTiers, start.DayNumber - today.DayNumber);

            // The refund is split across the bookings by their price; the last takes what's left.
            var share = index == bookings.Count - 1
                ? paidLeft
                : Math.Min(paidLeft, canceledTotal > 0m ? Money.Round(refunded * booking.Total / canceledTotal, booking.Currency) : 0m);

            paidLeft -= share;

            booking.Status = BookingStatus.Canceled;
            booking.CanceledUtc = now;
            booking.ModifiedUtc = now;
            booking.CancellationFee = Money.Round(booking.Total * feePercent / 100m, booking.Currency);
            booking.Refunded = share;
            booking.CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

            await _bookings.UpdateAsync(booking, cancellationToken);
        }

        if (order is not null)
        {
            await _orderService.AddNoteAsync(order, S["{0} canceled {1} days before, with a {2}% fee: {3} refunded.", label, quote.DaysBefore, quote.FeePercent, Products.Core.Services.ProductPriceFormatter.Format(refunded, first.Currency)], OrderNoteKind.Event, actorName, cancellationToken);
            await _emails.SendCanceledAsync(order, bookings, refunded, timeZone, cancellationToken);
        }

        return (true, refundErrors);
    }

    // Keeps the balance the booking's order still owes from being charged. A charge that is being sent isn't waited for.
    private async Task<(ILocker Locker, bool Locked)> LockBalanceAsync(Booking booking, CancellationToken cancellationToken)
        => _distributedLock is not null && await FindOwedTransactionIdAsync(booking, cancellationToken) is { } transactionId
            ? await _distributedLock.TryAcquireLockAsync(TransactionsConstants.ChargeLockPrefix + transactionId, DistributedLockExtensions.NoWaitTimeout, _cancellationLockExpiration)
            : (null, true);

    // The transaction of the balance the booking's order still owes, or null when it owes none.
    private async Task<string> FindOwedTransactionIdAsync(Booking booking, CancellationToken cancellationToken)
        => await _balances.FindByOrderAsync(booking.OrderId, cancellationToken) is { Status: BookingBalanceStatus.Scheduled or BookingBalanceStatus.Failed } balance &&
            !string.IsNullOrEmpty(balance.TransactionId)
                ? balance.TransactionId
                : null;

    private static bool IsCancelable(Booking booking)
        => booking.Status is BookingStatus.Confirmed or BookingStatus.Requested or BookingStatus.Held;

    // Lets go of what's owed on an order for canceled bookings: the whole balance when none of its other bookings is still
    // booked, otherwise only these bookings' part of it, so the rest of a series is still charged.
    private async Task ReduceBalanceAsync(Order order, IReadOnlyList<Booking> canceled, string reason, CancellationToken cancellationToken)
    {
        var ids = canceled.Select(booking => booking.ItemId).ToHashSet(StringComparer.Ordinal);
        var others = (await _bookings.ListByOrderAsync(order.ItemId, cancellationToken))
            .Where(booking => !ids.Contains(booking.ItemId) && IsCancelable(booking))
            .ToList();

        if (others.Count == 0)
        {
            await CancelBalanceAsync(order, reason, cancellationToken);

            return;
        }

        if (await _balances.FindByOrderAsync(order.ItemId, cancellationToken) is not { Status: BookingBalanceStatus.Scheduled or BookingBalanceStatus.Failed } balance ||
            await _transactionManager.FindByIdAsync(balance.TransactionId, cancellationToken) is not { OutstandingAmount: > 0m } transaction)
        {
            return;
        }

        // Each booking owes the order's balance in proportion to its price.
        var deferred = (order.Tenders ?? []).Where(tender => tender.ProviderKey == BookingsConstants.BalanceTenderKey).Sum(tender => tender.Amount);
        var orderTotal = order.Total ?? order.Subtotal;
        var waived = orderTotal > 0m
            ? Math.Min(transaction.OutstandingAmount, Money.Round(deferred * canceled.Sum(booking => booking.Total) / orderTotal, order.Currency))
            : 0m;

        if (waived <= 0m)
        {
            return;
        }

        var result = await _transactionCommands.AdjustAsync(transaction.ItemId, waived, TransactionAdjustmentKind.Waiver, reason, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("Part of the balance of order '{OrderNumber}' couldn't be waived: {Errors}", order.OrderNumber, string.Join(" ", result.Errors));

            return;
        }

        balance = await _balances.FindByIdAsync(balance.ItemId, cancellationToken) ?? balance;
        balance.Amount = Math.Max(0m, Money.Round(balance.Amount - waived, order.Currency));
        await _balances.UpdateAsync(balance, cancellationToken);
    }

    // Lets go of an order's balance: it's not charged, and what's owed on its invoice is waived.
    private async Task CancelBalanceAsync(Order order, string reason, CancellationToken cancellationToken)
    {
        if (await _balances.FindByOrderAsync(order.ItemId, cancellationToken) is not { Status: BookingBalanceStatus.Scheduled or BookingBalanceStatus.Failed } balance)
        {
            return;
        }

        balance.Status = BookingBalanceStatus.Canceled;
        await _balances.UpdateAsync(balance, cancellationToken);

        if (await _transactionManager.FindByIdAsync(balance.TransactionId, cancellationToken) is { OutstandingAmount: > 0m } transaction)
        {
            var result = await _transactionCommands.AdjustAsync(transaction.ItemId, transaction.OutstandingAmount, TransactionAdjustmentKind.Waiver, reason, cancellationToken);

            if (!result.Succeeded)
            {
                _logger.LogWarning("The balance of order '{OrderNumber}' couldn't be waived: {Errors}", order.OrderNumber, string.Join(" ", result.Errors));
            }
        }
    }

    // The booking of an order line, or one booking for each time of a time slot booked to repeat. Nothing when its dates
    // don't read right any more.
    private async Task<IReadOnlyList<Booking>> NewAsync(Order order, OrderLine line, ContentItem item, BookingPart part, CancellationToken cancellationToken)
    {
        line.Details.TryGetValue(BookingsConstants.Details.End, out var end);
        line.Details.TryGetValue(BookingsConstants.Details.Repeat, out var repeat);

        var keys = BookingSchedule.GetSlotKeys(part.Kind, line.Details[BookingsConstants.Details.Date], end);

        if (keys.Count == 0)
        {
            return [];
        }

        if (string.IsNullOrEmpty(repeat))
        {
            return [await NewAsync(order, line, part, keys, line.LineTotal)];
        }

        if (part.Kind != BookingKind.TimeSlot || BookingSchedule.GetSeries(keys[0], repeat, Math.Max(2, part.MaxOccurrences), out var times) is not null)
        {
            return [];
        }

        // The line's price is split across the times by each one's price, its own or the product's as the price providers
        // leave it, so canceling one gives back its part.
        var slots = await _capacity.ListSlotsAsync(line.ContentItemId, times, cancellationToken);
        item.TryGet<Products.Core.Models.ProductPart>(out var product);
        var occupancy = BookingCartLineHandler.Find(part, line.Details.GetValueOrDefault(BookingsConstants.Details.Occupancy));
        var weights = (await _pricing.GetPricesAsync(new BookingPriceRequest
        {
            ContentItem = item,
            Part = part,
            SlotKeys = times,
            Slots = slots,
            Occupancy = occupancy,
            People = Math.Max(1, occupancy?.People ?? 1),
            Currency = product?.Currency,
            ProductPrice = Products.Core.Services.ProductSale.GetPrice(product, null, _clock.UtcNow) ?? 0m,
        }, cancellationToken)).ToList();

        if (weights.Sum() <= 0m)
        {
            weights = [.. times.Select(_ => 1m)];
        }

        var seriesId = global::OrchardCore.IdGenerator.GenerateId();
        var totalWeight = weights.Sum();
        var left = line.LineTotal;
        var bookings = new List<Booking>();

        for (var index = 0; index < times.Count; index++)
        {
            var total = index == times.Count - 1 ? left : Money.Round(line.LineTotal * weights[index] / totalWeight, order.Currency);

            left -= total;

            var booking = await NewAsync(order, line, part, [times[index]], total);

            booking.SeriesId = seriesId;
            booking.SeriesRule = repeat;
            booking.SeriesIndex = index + 1;
            booking.SeriesCount = times.Count;
            bookings.Add(booking);
        }

        return bookings;
    }

    private async Task<Booking> NewAsync(Order order, OrderLine line, BookingPart part, IReadOnlyList<string> keys, decimal total)
    {
        var timeZone = await _capacity.GetTimeZoneAsync();
        var occupancy = BookingCartLineHandler.Find(part, line.Details.GetValueOrDefault(BookingsConstants.Details.Occupancy));
        var people = Math.Max(1, occupancy?.People ?? 1);
        var units = Math.Max(1, line.Quantity);
        var startsUtc = BookingSchedule.GetStartUtc(keys[0], timeZone).Value;
        var now = _clock.UtcNow;

        return new Booking
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            OrderId = order.ItemId,
            OrderNumber = order.OrderNumber,
            LineId = line.LineId,
            // An order without a cart, such as a request, is its own: re-pricing it counts what it holds as available to it.
            CartId = order.CartId ?? order.ItemId,
            ContentItemId = line.ContentItemId,
            Title = line.Title,
            Kind = part.Kind,
            SlotKeys = [.. keys],

            // A time slot reserves the product's resource calendar, such as a field's, while the Calendars feature is on.
            ResourceCalendarId = part.Kind == BookingKind.TimeSlot && !string.IsNullOrWhiteSpace(part.ResourceCalendarId) ? part.ResourceCalendarId.Trim() : null,
            StartsUtc = startsUtc,
            EndsUtc = part.Kind switch
            {
                BookingKind.Nightly => BookingSchedule.GetStartUtc(BookingSchedule.ToKey(DateOnly.FromDateTime(BookingSchedule.GetLocalStart(keys[^1]).Value).AddDays(1)), timeZone),
                BookingKind.TimeSlot => startsUtc.AddMinutes(Math.Max(5, part.SlotMinutes)),
                _ => null,
            },
            Units = units,
            People = units * people,
            Seats = units * BookingSchedule.GetSeatsPerUnit(part.Kind, people),
            OccupancyLabel = occupancy?.Label,
            Status = order.Quote is null ? BookingStatus.Held : BookingStatus.Requested,

            // A request is held until the store answers it; an unpaid order for as long as stock would be.
            HoldExpiresUtc = order.Quote is null ? now.Add(HoldTime) : null,
            UserId = order.UserId,
            CustomerName = order.CustomerName,
            CustomerEmail = order.CustomerEmail,
            Total = total,
            Currency = order.Currency,
            CancellationTiers = [.. (part.CancellationTiers ?? []).Select(tier => new BookingCancellationTier { DaysBefore = tier.DaysBefore, FeePercent = tier.FeePercent })],

            // Places offered from the date's waitlist are booked by the person they were offered to.
            WaitlistEntryId = line.Details.GetValueOrDefault(BookingsConstants.Details.Offer),
            CreatedUtc = now,
            ModifiedUtc = now,
        };
    }

    // Gives back what bookings that were never saved held, what they reserved on a resource calendar included.
    private async Task ReleaseAsync(IEnumerable<Booking> bookings, CancellationToken cancellationToken)
    {
        foreach (var booking in bookings)
        {
            await _capacity.CancelHoldAsync(booking, cancellationToken);
        }
    }
}

/// <summary>
/// What canceling a booking now would cost: how many days before its date it is, the fee's percent under its policy,
/// what was paid toward it, and what's refunded.
/// </summary>
public sealed record BookingCancellationQuote(int DaysBefore, decimal FeePercent, decimal Paid, decimal Refund);
