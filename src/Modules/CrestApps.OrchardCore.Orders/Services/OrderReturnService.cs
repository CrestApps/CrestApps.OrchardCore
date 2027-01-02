using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Returns, from the buyer's request to the store closing them: approved or declined, received (with what goes back
/// into stock, through the orders' event handlers), then refunded or exchanged. Each step is noted on the order and
/// emailed to the buyer.
/// </summary>
public sealed class OrderReturnService
{
    /// <summary>
    /// The number sequence series that return numbers come from.
    /// </summary>
    public const string ReturnNumberSeries = "Orders.Return";

    /// <summary>
    /// The first characters of a return number, such as RMA-261019-K3QZ7.
    /// </summary>
    public const string ReturnNumberPrefix = "RMA-";

    private const int MaxCommentLength = 2000;

    private const int ReturnCodeLength = 5;

    private const string RefundLockPrefix = "ORDER_RETURN_REFUND_";

    private static readonly TimeSpan _refundLockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _refundLockExpiration = TimeSpan.FromMinutes(5);

    private readonly IOrderReturnStore _returns;
    private readonly IOrderStore _orders;
    private readonly IOrderService _orderService;
    private readonly IEnumerable<IOrderEventHandler> _handlers;
    private readonly OrderOperationsService _operations;
    private readonly OrderReturnEmailSender _emails;
    private readonly INumberSequence _numberSequence;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;

    internal readonly IStringLocalizer S;

    public OrderReturnService(
        IOrderReturnStore returns,
        IOrderStore orders,
        IOrderService orderService,
        IEnumerable<IOrderEventHandler> handlers,
        OrderOperationsService operations,
        OrderReturnEmailSender emails,
        INumberSequence numberSequence,
        ISiteService siteService,
        IClock clock,
        ISession session,
        IDistributedLock distributedLock,
        IStringLocalizer<OrderReturnService> stringLocalizer)
    {
        _returns = returns;
        _orders = orders;
        _orderService = orderService;
        _handlers = handlers;
        _operations = operations;
        _emails = emails;
        _numberSequence = numberSequence;
        _siteService = siteService;
        _clock = clock;
        _session = session;
        _distributedLock = distributedLock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets what can still be returned of the order, by line id, or nothing when the window closed.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, int>> GetReturnableAsync(Order order, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<ReturnSettings>();

        return OrderReturnPolicy.IsOpen(order, settings, _clock.UtcNow)
            ? OrderReturnPolicy.GetReturnable(order, await _returns.ListByOrderAsync(order.ItemId, cancellationToken))
            : new Dictionary<string, int>();
    }

    /// <summary>
    /// Gets what somebody of the store can still take back of a paid order, by line id, also after the buyer's window
    /// closed.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units left to return by line id; empty for an order that isn't paid.</returns>
    public async Task<IReadOnlyDictionary<string, int>> GetReturnableByStaffAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return order.Status == OrderStatus.Paid
            ? OrderReturnPolicy.GetReturnable(order, await _returns.ListByOrderAsync(order.ItemId, cancellationToken))
            : new Dictionary<string, int>();
    }

    /// <summary>
    /// Records the buyer's request. Returns the return, or the problems for the buyer.
    /// </summary>
    public async Task<(OrderReturn Return, IReadOnlyList<string> Problems)> RequestAsync(Order order, OrderReturnRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(request);

        var settings = await _siteService.GetSettingsAsync<ReturnSettings>();

        // Somebody of the store can take goods back after the window closed; a buyer can't ask for it.
        var returnable = request.StaffName is null
            ? await GetReturnableAsync(order, cancellationToken)
            : await GetReturnableByStaffAsync(order, cancellationToken);
        var problems = new List<string>();
        var lines = new List<OrderReturnLine>();

        // What is left of each line, counted down as the request takes it: a request can name a line more than once.
        var leftByLine = new Dictionary<string, int>(returnable, StringComparer.Ordinal);

        if (returnable.Count == 0)
        {
            problems.Add(S["This order can no longer be returned online. Contact us and we'll help."]);

            return (null, problems);
        }

        var returnedAmounts = new Dictionary<string, decimal>(OrderReturnPolicy.GetReturnedAmounts(await _returns.ListByOrderAsync(order.ItemId, cancellationToken)), StringComparer.Ordinal);

        foreach (var (lineId, quantity, reason) in request.Lines.Where(line => line.Quantity > 0))
        {
            var line = order.Lines.FirstOrDefault(entry => entry.LineId == lineId);

            if (line is null || !leftByLine.TryGetValue(lineId, out var left))
            {
                continue;
            }

            if (quantity > left)
            {
                problems.Add(S["Only {0} of {1} can be returned.", left, line.Title]);

                continue;
            }

            if (string.IsNullOrWhiteSpace(reason) || !settings.GetReasons().Contains(reason, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add(S["Choose why you're returning {0}.", line.Title]);

                continue;
            }

            var returnedAmount = returnedAmounts.GetValueOrDefault(lineId);
            var paidAmount = OrderReturnPolicy.PaidAmountOf(order, line, left, returnedAmount, quantity);

            leftByLine[lineId] = left - quantity;
            returnedAmounts[lineId] = returnedAmount + paidAmount;

            lines.Add(new OrderReturnLine
            {
                LineId = line.LineId,
                Title = OrderLineText.Describe(line),
                Sku = line.Sku,
                Quantity = quantity,
                UnitPrice = OrderReturnPolicy.UnitPriceOf(order, line),
                PaidAmount = paidAmount,
                Reason = reason.Trim(),
            });
        }

        if (problems.Count == 0 && lines.Count == 0)
        {
            problems.Add(S["Choose how many of an item to return."]);
        }

        var resolution = settings.AllowExchanges ? request.Resolution : OrderReturnResolution.Refund;

        if (resolution == OrderReturnResolution.Exchange && string.IsNullOrWhiteSpace(request.ExchangeFor))
        {
            problems.Add(S["Tell us what you'd like instead, such as another size or color."]);
        }

        if (problems.Count > 0)
        {
            return (null, problems);
        }

        var now = _clock.UtcNow;
        var orderReturn = new OrderReturn
        {
            ItemId = UniqueId.GenerateId(),
            Number = await NewNumberAsync(now, cancellationToken),
            OrderId = order.ItemId,
            OrderNumber = order.OrderNumber,
            UserId = order.UserId,
            CustomerName = order.CustomerName,
            CustomerEmail = order.CustomerEmail,
            Currency = order.Currency,
            Lines = lines,
            Resolution = resolution,
            ExchangeFor = resolution == OrderReturnResolution.Exchange ? Trim(request.ExchangeFor, 500) : null,
            Comment = Trim(request.Comment, MaxCommentLength),
            Status = OrderReturnStatus.Requested,
            CreatedUtc = now,
            ModifiedUtc = now,
        };

        await _returns.CreateAsync(orderReturn, cancellationToken);
        await _orderService.AddNoteAsync(order, S["Return {0} requested: {1}.", orderReturn.Number, Describe(orderReturn)], OrderNoteKind.Event, request.StaffName ?? order.CustomerName, cancellationToken);

        // The buyer didn't write this one: they hear from the store once it is approved.
        if (request.StaffName is null)
        {
            await _emails.SendAsync(orderReturn, OrderReturnEmailKind.Requested, cancellationToken);
        }

        return (orderReturn, []);
    }

    /// <summary>
    /// Withdraws a request the store hasn't answered yet.
    /// </summary>
    public async Task<bool> WithdrawAsync(OrderReturn orderReturn, CancellationToken cancellationToken = default)
    {
        if (orderReturn.Status != OrderReturnStatus.Requested)
        {
            return false;
        }

        await CloseAsync(orderReturn, OrderReturnStatus.Canceled, S["Return {0} withdrawn by the buyer.", orderReturn.Number], actorName: orderReturn.CustomerName, cancellationToken);

        return true;
    }

    public async Task<bool> ApproveAsync(OrderReturn orderReturn, string message, string actorName, CancellationToken cancellationToken = default)
    {
        if (orderReturn.Status != OrderReturnStatus.Requested)
        {
            return false;
        }

        var now = _clock.UtcNow;

        orderReturn.Status = OrderReturnStatus.Approved;
        orderReturn.StoreMessage = Trim(message, MaxCommentLength);
        orderReturn.ApprovedUtc = orderReturn.ModifiedUtc = now;

        await _returns.UpdateAsync(orderReturn, cancellationToken);
        await NoteAsync(orderReturn, S["Return {0} approved.", orderReturn.Number], actorName, cancellationToken);
        await _emails.SendAsync(orderReturn, OrderReturnEmailKind.Approved, cancellationToken);

        return true;
    }

    public async Task<bool> RejectAsync(OrderReturn orderReturn, string message, string actorName, CancellationToken cancellationToken = default)
    {
        if (!OrderReturnPolicy.CanDecline(orderReturn) || string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        orderReturn.StoreMessage = Trim(message, MaxCommentLength);

        await CloseAsync(orderReturn, OrderReturnStatus.Rejected, S["Return {0} declined: {1}", orderReturn.Number, orderReturn.StoreMessage], actorName, cancellationToken);
        await _emails.SendAsync(orderReturn, OrderReturnEmailKind.Rejected, cancellationToken);

        return true;
    }

    /// <summary>
    /// Records that the items came back. The lines named in <paramref name="restockLineIds"/> go back into stock, at
    /// <paramref name="locationId"/> or where they were sold from.
    /// </summary>
    public async Task<bool> ReceiveAsync(OrderReturn orderReturn, IReadOnlyCollection<string> restockLineIds, string locationId, string actorId, string actorName, CancellationToken cancellationToken = default)
    {
        if (orderReturn.Status is not (OrderReturnStatus.Requested or OrderReturnStatus.Approved) ||
            await _orders.FindByIdAsync(orderReturn.OrderId, cancellationToken) is not { } order)
        {
            return false;
        }

        var now = _clock.UtcNow;
        var returned = new List<OrderReturnedLine>();

        foreach (var line in orderReturn.Lines)
        {
            line.Restocked = restockLineIds?.Contains(line.LineId) == true;

            if (order.Lines.FirstOrDefault(entry => entry.LineId == line.LineId) is { } orderLine)
            {
                returned.Add(new OrderReturnedLine(orderLine, line.Quantity, line.Restocked));
            }
        }

        orderReturn.Status = OrderReturnStatus.Received;
        orderReturn.RestockLocationId = string.IsNullOrWhiteSpace(locationId) ? null : locationId;
        orderReturn.ApprovedUtc ??= now;
        orderReturn.ReceivedUtc = orderReturn.ModifiedUtc = now;

        var context = new OrderReturnedContext(order, orderReturn, returned)
        {
            LocationId = orderReturn.RestockLocationId,
            ActorId = actorId,
            ActorName = actorName,
        };

        foreach (var handler in _handlers)
        {
            await handler.ReturnedAsync(context, cancellationToken);
        }

        await _returns.UpdateAsync(orderReturn, cancellationToken);

        var restocked = orderReturn.Lines.Where(line => line.Restocked).Sum(line => line.Quantity);

        await NoteAsync(orderReturn, restocked > 0
            ? S["Return {0} received; {1} back in stock.", orderReturn.Number, restocked]
            : S["Return {0} received; nothing back in stock.", orderReturn.Number], actorName, cancellationToken);

        return true;
    }

    /// <summary>
    /// Gives the buyer <paramref name="amount"/> back for the return and closes it. Returns the problems, if any.
    /// </summary>
    /// <remarks>
    /// It is committed before it returns, on the return as it is then rather than on <paramref name="orderReturn"/>: read
    /// the return again to show it.
    /// </remarks>
    public async Task<IReadOnlyList<string>> RefundAsync(OrderReturn orderReturn, decimal amount, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderReturn);

        // One refund of a return at a time: the one that closes it leaves nothing for the next to give back again.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(RefundLockPrefix + orderReturn.ItemId, _refundLockTimeout, _refundLockExpiration);

        if (!locked)
        {
            return [S["Another refund of this return is in progress. Try again in a moment."]];
        }

        await using (locker)
        {
            orderReturn = await ReadAgainAsync(orderReturn, cancellationToken);

            if (orderReturn.Status is not (OrderReturnStatus.Approved or OrderReturnStatus.Received) ||
                await _orders.FindByIdAsync(orderReturn.OrderId, cancellationToken) is not { } order)
            {
                return [S["This return can't be refunded now."]];
            }

            var result = await _operations.RefundAsync(order, amount, S["Return {0}", orderReturn.Number], restock: false, actorName, cancellationToken);

            // The refund saved the session, which let go of the return. From here on the money may have moved, so what went
            // back is recorded even when whoever asked for it is gone.
            orderReturn = await ReadAgainAsync(orderReturn, CancellationToken.None);
            orderReturn.RefundedAmount += result.Refunded;

            if (result.Errors.Count > 0)
            {
                // Part of the money may have gone back before the refund stopped: the return then stays open for the rest.
                // The callers let go of the session when there are problems, so it is committed here: without it a retry
                // would give the same money back again.
                if (result.Refunded > 0m)
                {
                    orderReturn.ModifiedUtc = _clock.UtcNow;

                    await _returns.UpdateAsync(orderReturn, CancellationToken.None);
                    await _session.SaveChangesAsync(CancellationToken.None);
                }

                return [.. result.Errors];
            }

            await CloseAsync(orderReturn, OrderReturnStatus.Completed, S["Return {0} refunded: {1}.", orderReturn.Number, ProductPriceFormatter.Format(result.Refunded, order.Currency)], actorName, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        await _emails.SendAsync(orderReturn, OrderReturnEmailKind.Refunded, cancellationToken);

        return [];
    }

    // Saves what the session holds and reads the return as it is now, not as this request read it earlier.
    private async Task<OrderReturn> ReadAgainAsync(OrderReturn orderReturn, CancellationToken cancellationToken)
    {
        await _session.SaveChangesAsync(cancellationToken);

        return await _returns.FindByIdAsync(orderReturn.ItemId, cancellationToken) ?? orderReturn;
    }

    /// <summary>
    /// Closes an exchange once the replacement is on its way.
    /// </summary>
    public async Task<bool> CompleteExchangeAsync(OrderReturn orderReturn, string message, string actorName, CancellationToken cancellationToken = default)
    {
        if (orderReturn.Resolution != OrderReturnResolution.Exchange || orderReturn.Status is not (OrderReturnStatus.Approved or OrderReturnStatus.Received))
        {
            return false;
        }

        orderReturn.StoreMessage = Trim(message, MaxCommentLength) ?? orderReturn.StoreMessage;

        await CloseAsync(orderReturn, OrderReturnStatus.Completed, S["Return {0} exchanged.", orderReturn.Number], actorName, cancellationToken);
        await _emails.SendAsync(orderReturn, OrderReturnEmailKind.Exchanged, cancellationToken);

        return true;
    }

    private async Task CloseAsync(OrderReturn orderReturn, OrderReturnStatus status, string note, string actorName, CancellationToken cancellationToken)
    {
        orderReturn.Status = status;
        orderReturn.ClosedUtc = orderReturn.ModifiedUtc = _clock.UtcNow;

        await _returns.UpdateAsync(orderReturn, cancellationToken);
        await NoteAsync(orderReturn, note, actorName, cancellationToken);
    }

    private async Task NoteAsync(OrderReturn orderReturn, string note, string actorName, CancellationToken cancellationToken)
    {
        if (await _orders.FindByIdAsync(orderReturn.OrderId, cancellationToken) is { } order)
        {
            await _orderService.AddNoteAsync(order, note, OrderNoteKind.Event, actorName, cancellationToken);
        }
    }

    private static string Describe(OrderReturn orderReturn)
        => string.Join(", ", orderReturn.Lines.Select(line => $"{line.Quantity} × {line.Title} ({line.Reason})"));

    private static string Trim(string value, int maxLength)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } trimmed && trimmed.Length > maxLength ? trimmed[..maxLength] : value.Trim();

    // A number the buyer can read out: the date and five characters made from the return's place in a locked sequence,
    // such as RMA-261019-K3QZ7. RMA, not R, so a return is never mistaken for a receipt (R-1001).
    private async Task<string> NewNumberAsync(DateTime now, CancellationToken cancellationToken)
    {
        var sequence = await _numberSequence.NextAsync(ReturnNumberSeries, cancellationToken: cancellationToken);

        return $"{ReturnNumberPrefix}{now.ToString("yyMMdd", CultureInfo.InvariantCulture)}-{ReadableCodes.FromNumber(sequence, ReturnCodeLength)}";
    }
}

/// <summary>
/// What the buyer asked for: units of lines with a reason each, and their money back or something else.
/// </summary>
public sealed class OrderReturnRequest
{
    public IReadOnlyList<(string LineId, int Quantity, string Reason)> Lines { get; init; } = [];

    public OrderReturnResolution Resolution { get; init; }

    public string ExchangeFor { get; init; }

    public string Comment { get; init; }

    /// <summary>
    /// Gets or sets who of the store makes the return for the buyer, or <see langword="null"/> when the buyer asks
    /// themselves. The store can make one after the window closed, and the buyer is not emailed about the request.
    /// </summary>
    public string StaffName { get; init; }
}
