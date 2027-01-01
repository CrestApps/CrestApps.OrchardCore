using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Orders.Core.Services;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Has something else happen while a checkout is canceled, before the site's own handlers let go of what it held.
/// </summary>
public sealed class CanceledCheckoutHook : CheckoutHandlerBase
{
    /// <summary>
    /// Gets or sets what happens, once.
    /// </summary>
    public Func<Task> Once { get; set; }

    public override Task CanceledAsync(CheckoutFlowCanceledContext context)
    {
        var once = Once;
        Once = null;

        return once?.Invoke() ?? Task.CompletedTask;
    }
}

/// <summary>
/// A handler of canceled orders that fails while a test says so.
/// </summary>
public sealed class CanceledOrderHook : OrderEventHandlerBase
{
    /// <summary>
    /// Gets or sets whether it fails.
    /// </summary>
    public bool Fails { get; set; }

    public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        => Fails ? throw new InvalidOperationException("The order's cancellation can't be handled.") : Task.CompletedTask;
}
