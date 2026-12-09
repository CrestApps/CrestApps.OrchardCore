using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PointOfSale.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.PointOfSale.Services;

/// <summary>
/// Returns at the till, for the till app's API and the <c>refundPosSale</c> AI tool alike: a register sale, or an online
/// order for staff who manage orders, is refunded through the order's own refund (card first), its items restocked unless
/// told not to, and what the card didn't cover is given back in cash out of the register's open drawer.
/// </summary>
internal sealed class PosReturnService
{
    private readonly IOrderStore _orders;
    private readonly IRegisterShiftStore _shiftStore;
    private readonly PosShiftService _shifts;
    private readonly IOrderOperationsService _operations;
    private readonly IAuthorizationService _authorizationService;
    private readonly ICheckoutTenderLedger _ledger;

    public PosReturnService(
        IOrderStore orders,
        IRegisterShiftStore shiftStore,
        PosShiftService shifts,
        IOrderOperationsService operations,
        IAuthorizationService authorizationService,
        ICheckoutTenderLedger ledger)
    {
        _orders = orders;
        _shiftStore = shiftStore;
        _shifts = shifts;
        _operations = operations;
        _authorizationService = authorizationService;
        _ledger = ledger;
    }

    /// <summary>
    /// Returns a paid order a staff member may return at a till: the store's register sales, and an online order only for
    /// staff who manage orders. Returns <see langword="null"/> otherwise.
    /// </summary>
    /// <param name="orderId">The order's id.</param>
    /// <param name="user">The staff member.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<Order> FindReturnableAsync(string orderId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(orderId) &&
            await _orders.FindByIdAsync(orderId, cancellationToken) is { Status: OrderStatus.Paid } order &&
            (OrderChannels.IsCounterSale(order) || await _authorizationService.AuthorizeAsync(user, OrderPermissions.ManageOrders))
                ? order
                : null;

    /// <summary>
    /// Refunds an order at a register: all of what can still be refunded, or an amount, restocking its items unless told
    /// not to, and gives back in cash, out of the register's open drawer, what the refund put back on the sale's cash.
    /// </summary>
    /// <param name="register">The register the return is made at; it needs an open shift.</param>
    /// <param name="order">The paid order, from <see cref="FindReturnableAsync"/>.</param>
    /// <param name="amount">The amount to refund, or <see langword="null"/> for all of it.</param>
    /// <param name="reason">Why, or <see langword="null"/>.</param>
    /// <param name="restock">Whether the items go back in stock.</param>
    /// <param name="user">The staff member.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was refunded and given back in cash, or why nothing was.</returns>
    public async Task<PosReturnResult> ReturnAsync(Register register, Order order, decimal? amount, string reason, bool restock, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(register);
        ArgumentNullException.ThrowIfNull(order);

        // Cash given back comes out of this register's drawer, so the drawer must be open to count it.
        if (await _shiftStore.FindOpenAsync(register.ItemId, cancellationToken) is not { } shift)
        {
            return new PosReturnResult { ShiftClosed = true };
        }

        var cashBefore = await GetCashHeldAsync(order, cancellationToken);
        var result = await _operations.RefundAsync(order, amount, string.IsNullOrWhiteSpace(reason) ? "Returned at the till" : reason.Trim(), restock, PosShiftService.GetName(user), asStoreCredit: false, cancellationToken);

        if (!result.Succeeded)
        {
            return new PosReturnResult { Errors = result.Errors };
        }

        // What the refund put back on the sale's cash goes back in cash, out of this register's drawer. The card is
        // refunded first, so this is only what the card didn't cover.
        var cashBack = Math.Max(0m, cashBefore - await GetCashHeldAsync(order, cancellationToken));

        if (cashBack > 0m)
        {
            await _shifts.MoveCashAsync(shift, -cashBack, $"Refund of order {order.OrderNumber}", user, cancellationToken);
        }

        return new PosReturnResult
        {
            Succeeded = true,
            ShiftId = shift.ItemId,
            Refunded = result.Refunded,
            CashBack = cashBack,
            Messages = result.Messages,
        };
    }

    // The cash a sale was paid with that hasn't been given back yet.
    private async Task<decimal> GetCashHeldAsync(Order order, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(order.CheckoutSessionId)
            ? 0m
            : (await _ledger.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken))
                .Where(hold => hold.ProviderKey == PosConstants.CashTenderKey)
                .Sum(hold => hold.Amount - hold.ReturnedAmount);
}

/// <summary>
/// What a return at the till did.
/// </summary>
internal sealed class PosReturnResult
{
    /// <summary>
    /// Gets whether the order was refunded.
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// Gets whether nothing was refunded because the register has no open shift.
    /// </summary>
    public bool ShiftClosed { get; init; }

    /// <summary>
    /// Gets why the refund failed.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets the open shift whose drawer gave the cash back.
    /// </summary>
    public string ShiftId { get; init; }

    /// <summary>
    /// Gets what was refunded.
    /// </summary>
    public decimal Refunded { get; init; }

    /// <summary>
    /// Gets what was given back in cash out of the drawer.
    /// </summary>
    public decimal CashBack { get; init; }

    /// <summary>
    /// Gets what the refund said, such as the items restocked.
    /// </summary>
    public IReadOnlyList<string> Messages { get; init; } = [];
}
