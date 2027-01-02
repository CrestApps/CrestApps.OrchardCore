using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Checks an order's stock again before its payment starts, so a buyer whose hold ran out isn't charged for units that
/// were sold since.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders, CheckoutConstants.Features.Area)]
public sealed class CheckoutStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ICheckoutPaymentGate, InventoryHoldPaymentGate>();
}
