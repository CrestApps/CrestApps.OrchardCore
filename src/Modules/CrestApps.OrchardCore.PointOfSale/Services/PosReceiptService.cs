using System.Security.Claims;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PointOfSale.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PointOfSale.Services;

/// <summary>
/// A register sale's receipt for the till app's API and the <c>emailPosReceipt</c> AI tool alike: finds a register sale
/// for staff who may sell at its register, and emails its branded receipt (the Receipts settings) as the register receipt
/// email, which the store can write its own template of.
/// </summary>
internal sealed class PosReceiptService
{
    private readonly IOrderStore _orders;
    private readonly IRegisterStore _registers;
    private readonly PosShiftService _shifts;
    private readonly ICommerceEmailSender _emailSender;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public PosReceiptService(
        IOrderStore orders,
        IRegisterStore registers,
        PosShiftService shifts,
        ICommerceEmailSender emailSender,
        IServiceProvider services,
        IStringLocalizer<PosReceiptService> stringLocalizer)
    {
        _orders = orders;
        _registers = registers;
        _shifts = shifts;
        _emailSender = emailSender;
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns a register's sale for someone who may sell at that register, or <see langword="null"/>.
    /// </summary>
    /// <param name="orderId">The sale's order id.</param>
    /// <param name="user">The staff member.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<Order> FindSaleAsync(string orderId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(orderId) &&
            await _orders.FindByIdAsync(orderId, cancellationToken) is { } order &&
            OrderChannels.IsCounterSale(order) &&
            await _registers.FindByIdAsync(order.RegisterId, cancellationToken) is { } register &&
            await _shifts.MaySellAtAsync(user, register)
                ? order
                : null;

    /// <summary>
    /// Emails a register sale's receipt to an address.
    /// </summary>
    /// <param name="order">The sale.</param>
    /// <param name="email">The address, which has to contain an @.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was sent, or why not.</returns>
    public async Task<PosReceiptEmailResult> EmailAsync(Order order, string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        email = email?.Trim();

        if (string.IsNullOrEmpty(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            return PosReceiptEmailResult.InvalidAddress;
        }

        if (!_emailSender.CanSend || await PosReceipts.RenderAsync(order, _services) is not { } html)
        {
            return PosReceiptEmailResult.NotAvailable;
        }

        var sent = await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = PosReceipts.EmailKind,
            To = email,
            Models = OrderEmailModels.For(order),
            Reference = order.OrderNumber,
        }, _ => Task.FromResult(new CommerceEmailContent
        {
            Subject = S["Receipt for order {0}", order.OrderNumber],
            Html = html,
        }), cancellationToken);

        return sent ? PosReceiptEmailResult.Sent : PosReceiptEmailResult.Failed;
    }
}

/// <summary>
/// What emailing a register receipt did.
/// </summary>
internal enum PosReceiptEmailResult
{
    /// <summary>
    /// It was sent.
    /// </summary>
    Sent,

    /// <summary>
    /// The address isn't an e-mail address.
    /// </summary>
    InvalidAddress,

    /// <summary>
    /// The Receipts or Email features are off.
    /// </summary>
    NotAvailable,

    /// <summary>
    /// The e-mail couldn't be sent.
    /// </summary>
    Failed,
}
