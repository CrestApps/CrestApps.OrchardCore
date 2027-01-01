using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Handlers;

/// <summary>
/// Checks an order's stock again before its payment starts, so a buyer whose hold ran out isn't charged for units
/// someone else bought since. The holds the order still has are kept for the payment, and lines whose hold ran out are
/// held again; when the units are gone, the payment is refused and nothing is charged. What is held is committed here,
/// before a provider is asked, so a hold another request changed at the same moment refuses the payment instead of being
/// found out after it.
/// </summary>
/// <remarks>
/// The holds are kept in a scope of their own. A YesSql session whose save failed drops every later save without an error,
/// and the request goes on after a refusal: an agent's checkout, for example, still saves what it tells the buyer.
/// </remarks>
internal sealed class InventoryHoldPaymentGate : ICheckoutPaymentGate
{
    private readonly IOrderStore _orders;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public InventoryHoldPaymentGate(
        IOrderStore orders,
        ISiteService siteService,
        IClock clock,
        ISession session,
        IStringLocalizer<InventoryHoldPaymentGate> stringLocalizer)
    {
        _orders = orders;
        _siteService = siteService;
        _clock = clock;
        _session = session;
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

        var requests = InventoryOrderEventHandler.ToRequests(order).ToArray();
        StockReservationResult result = null;

        // What the request saved so far, such as the order and its holds, is committed first: the other scope then sees it, and
        // the two don't wait for each other's write. The Orders gate commits the same session for every order, so a conflict
        // here is nothing new to the engine, which refuses the payment.
        await _session.SaveChangesAsync(cancellationToken);

        try
        {
            await ShellScope.UsingChildScopeAsync(async scope =>
            {
                result = await scope.ServiceProvider.GetRequiredService<IInventoryService>().RenewHoldsAsync(order.ItemId, requests, expires, cancellationToken);

                // Committed before any provider is asked: a payment never starts on a hold that couldn't be kept.
                await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
            });
        }
        catch (ConcurrencyException)
        {
            // The sweep let the hold go, or the stock changed, at this very moment. Nothing of this try is kept, and the next
            // one reads the stock as it is.
            context.Refuse(S["The stock of your items changed just as you paid, so the payment wasn't started. Please try again. You weren't charged."]);

            return;
        }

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
