using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// Orders a purchase order, the one way Commerce › Purchase orders and the purchase order AI tools do it: the
/// <see cref="IPurchaseOrderHandler"/>s run first and can hold it for an approval. An ordered order whose money terms
/// change (supplier, currency or a line's cost) is asked about again, and goes back for approval when a handler wants
/// one; while it waits for approval those terms don't change. Canceling and deleting go through it too, so the handlers
/// release what the order was for. The order is saved in the caller's unit of work.
/// </summary>
public sealed class PurchaseOrderOrdering
{
    private readonly IPurchaseOrderStore _orders;
    private readonly IPurchaseOrderHandler[] _handlers;
    private readonly IClock _clock;
    private readonly IPurchaseCurrencyProvider _currencies;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderOrdering"/> class.
    /// </summary>
    /// <param name="orders">The purchase order store.</param>
    /// <param name="handlers">The handlers asked before an order is ordered and told when one is closed.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="currencies">The currencies the business buys in.</param>
    public PurchaseOrderOrdering(
        IPurchaseOrderStore orders,
        IEnumerable<IPurchaseOrderHandler> handlers,
        IClock clock,
        IPurchaseCurrencyProvider currencies = null)
    {
        _orders = orders;
        _handlers = handlers?.ToArray() ?? [];
        _clock = clock;
        _currencies = currencies;
    }

    /// <summary>
    /// Marks a draft with lines ordered, or holds it for approval when a handler asks for one.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="user">Who orders it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    public async Task<PurchaseOrderOrderingOutcome> MarkOrderedAsync(PurchaseOrder order, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!order.IsDraft)
        {
            return PurchaseOrderOrderingOutcome.NotDraft;
        }

        if (order.Lines.Count == 0)
        {
            return PurchaseOrderOrderingOutcome.NoLines;
        }

        if (!await SetCurrencyAsync(order, cancellationToken))
        {
            return PurchaseOrderOrderingOutcome.UnknownCurrency;
        }

        var now = _clock.UtcNow;

        if (await NeedsApprovalAsync(order, user, cancellationToken))
        {
            order.Status = PurchaseOrderStatus.PendingApproval;
            order.ModifiedUtc = now;
            await _orders.UpdateAsync(order, cancellationToken);

            return PurchaseOrderOrderingOutcome.PendingApproval;
        }

        order.Status = PurchaseOrderStatus.Ordered;
        order.OrderedUtc = order.ModifiedUtc = now;
        await _orders.UpdateAsync(order, cancellationToken);

        return PurchaseOrderOrderingOutcome.Ordered;
    }

    /// <summary>
    /// Checks an order whose details or lines were just changed against its terms before the change. A draft changes
    /// freely. An order waiting for approval keeps its terms. An ordered order whose terms changed is asked about again:
    /// when a handler wants an approval it goes back to <see cref="PurchaseOrderStatus.PendingApproval"/>, or the change
    /// is refused once stock has arrived. The caller saves the order unless the outcome is a refusal.
    /// </summary>
    /// <param name="order">The purchase order, changed.</param>
    /// <param name="before">Its terms before the change, from <see cref="PurchaseOrderTerms.Of"/>.</param>
    /// <param name="user">Who changes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    public async Task<PurchaseOrderOrderingOutcome> TermsChangedAsync(PurchaseOrder order, PurchaseOrderTerms before, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(before);

        if (order.IsDraft || before.Equals(PurchaseOrderTerms.Of(order)))
        {
            return PurchaseOrderOrderingOutcome.Unchanged;
        }

        if (order.Status == PurchaseOrderStatus.PendingApproval)
        {
            return PurchaseOrderOrderingOutcome.RefusedWhilePending;
        }

        if (!await SetCurrencyAsync(order, cancellationToken))
        {
            return PurchaseOrderOrderingOutcome.UnknownCurrency;
        }

        if (!await NeedsApprovalAsync(order, user, cancellationToken))
        {
            return PurchaseOrderOrderingOutcome.Ordered;
        }

        if (order.Received > 0)
        {
            return PurchaseOrderOrderingOutcome.RefusedAfterReceipt;
        }

        order.Status = PurchaseOrderStatus.PendingApproval;
        order.OrderedUtc = null;

        return PurchaseOrderOrderingOutcome.PendingApproval;
    }

    /// <summary>
    /// Cancels a purchase order not yet received or canceled; what was received stays in stock. The handlers release
    /// what it was for, such as its requisition lines or a pending approval.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when it can't be canceled.</returns>
    public async Task<bool> CancelAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!PurchaseOrderRules.CanChange(order))
        {
            return false;
        }

        order.Status = PurchaseOrderStatus.Canceled;
        order.ModifiedUtc = _clock.UtcNow;
        await _orders.UpdateAsync(order, cancellationToken);
        await ClosedAsync(order, cancellationToken);

        return true;
    }

    /// <summary>
    /// Deletes a draft; an order sent to a supplier is canceled instead. The handlers release what it was for.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when it isn't a draft.</returns>
    public async Task<bool> DeleteAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!order.IsDraft)
        {
            return false;
        }

        await _orders.DeleteAsync(order, cancellationToken);
        await ClosedAsync(order, cancellationToken);

        return true;
    }

    // An order without a currency is in the site's, which its page shows. A policy "over 1,000 USD" would never match it
    // otherwise, nor one in a code nobody knows, and it would be ordered without the approval.
    private async Task<bool> SetCurrencyAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        if (_currencies is null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(order.Currency))
        {
            order.Currency = await _currencies.GetDefaultAsync(cancellationToken);

            return true;
        }

        return await _currencies.IsAcceptedAsync(order.Currency, cancellationToken);
    }

    private async Task ClosedAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        foreach (var handler in _handlers)
        {
            await handler.ClosedAsync(order, cancellationToken);
        }
    }

    private async Task<bool> NeedsApprovalAsync(PurchaseOrder order, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var ordering = new PurchaseOrderOrderingContext(order, user);

        foreach (var handler in _handlers)
        {
            await handler.OrderingAsync(ordering, cancellationToken);
        }

        return ordering.NeedsApproval;
    }
}

/// <summary>
/// What ordering, or changing an ordered purchase order, did.
/// </summary>
public enum PurchaseOrderOrderingOutcome
{
    /// <summary>
    /// The money terms did not change.
    /// </summary>
    Unchanged,

    /// <summary>
    /// The order is ordered.
    /// </summary>
    Ordered,

    /// <summary>
    /// The order waits for an approval before it is ordered.
    /// </summary>
    PendingApproval,

    /// <summary>
    /// Only a draft can be marked ordered.
    /// </summary>
    NotDraft,

    /// <summary>
    /// A draft without lines can't be ordered.
    /// </summary>
    NoLines,

    /// <summary>
    /// The terms of an order waiting for approval don't change.
    /// </summary>
    RefusedWhilePending,

    /// <summary>
    /// The change needs an approval, but stock has already arrived for the order.
    /// </summary>
    RefusedAfterReceipt,

    /// <summary>
    /// The order is in a currency the site doesn't manage.
    /// </summary>
    UnknownCurrency,
}

/// <summary>
/// What a purchase order commits to pay: the supplier, the currency, and each line's quantity and cost.
/// </summary>
public sealed record PurchaseOrderTerms(string Supplier, string SupplierAccountId, string Currency, string Lines)
{
    /// <summary>
    /// Reads a purchase order's terms.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <returns>The terms.</returns>
    public static PurchaseOrderTerms Of(PurchaseOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);

        return new PurchaseOrderTerms(
            order.Supplier,
            order.SupplierAccountId,
            order.Currency,
            string.Join('|', order.Lines.Select(line => string.Join(':', line.LineId, line.StockItemId, line.Ordered.ToString(System.Globalization.CultureInfo.InvariantCulture), Normalize(line.UnitCost).ToString(System.Globalization.CultureInfo.InvariantCulture)))));
    }

    // 1.5 and 1.50 are the same cost: the trailing zeros a form posts don't make a change.
    private static decimal Normalize(decimal value)
        => value / 1.000000000000000000000000000000000m;
}
