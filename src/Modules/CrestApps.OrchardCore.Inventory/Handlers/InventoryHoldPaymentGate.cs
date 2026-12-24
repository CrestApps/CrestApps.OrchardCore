using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.Handlers;

/// <summary>
/// Checks an order's stock again before its payment starts, so a buyer whose hold ran out isn't charged for units
/// someone else bought since. The holds the order still has are kept for the payment, and lines whose hold ran out are
/// held again; when the units are gone, the payment is refused and nothing is charged.
/// </summary>
internal sealed class InventoryHoldPaymentGate : ICheckoutPaymentGate
{
    private readonly IInventoryService _inventory;
    private readonly IOrderStore _orders;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public InventoryHoldPaymentGate(
        IInventoryService inventory,
        IOrderStore orders,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<InventoryHoldPaymentGate> stringLocalizer)
    {
        _inventory = inventory;
        _orders = orders;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(session.ReferenceId) ||
            await _orders.FindByIdAsync(session.ReferenceId, cancellationToken) is not { } order ||
            order.Status is OrderStatus.Paid or OrderStatus.Canceled)
        {
            return;
        }

        var settings = await _siteService.GetSettingsAsync<InventorySettings>();
        var expires = _clock.UtcNow.AddMinutes(Math.Max(1, settings.HoldMinutes));

        var result = await _inventory.RenewHoldsAsync(order.ItemId, InventoryOrderEventHandler.ToRequests(order), expires, cancellationToken);

        if (result.Shortages.Count == 0)
        {
            return;
        }

        var problems = result.Shortages.Select(shortage => shortage.Available > 0
            ? S["Only {0} of {1} left.", shortage.Available, shortage.Item.Title].Value
            : S["{0} is out of stock.", shortage.Item.Title].Value);

        context.Refuse(S["The time we held your items for ran out, and they're no longer all available. {0} You weren't charged.", string.Join(" ", problems)]);
    }
}
