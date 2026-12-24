using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Bookings.Handlers;

/// <summary>
/// Checks an order's dates again before its payment starts, so a buyer whose hold ran out isn't charged for places
/// someone else booked since. Holds still in place last for the payment, and bookings whose hold ran out take their dates
/// again; when the dates are full, the payment is refused and nothing is charged.
/// </summary>
internal sealed class BookingHoldPaymentGate : ICheckoutPaymentGate
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IOrderStore _orders;

    public BookingHoldPaymentGate(IServiceProvider serviceProvider, IOrderStore orders)
    {
        _serviceProvider = serviceProvider;
        _orders = orders;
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

        // Resolved here, like the order handler does: the booking service reaches the order service, which reaches the
        // checkout.
        if (await _serviceProvider.GetRequiredService<BookingService>().RenewHoldsAsync(order, cancellationToken) is { } problem)
        {
            context.Refuse(problem);
        }
    }
}
