using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Bookings.Handlers;

/// <summary>
/// Books an order's booking lines when it's placed, holding their dates, confirms them when it's paid, gives their dates
/// back when it's canceled, and reports the refunds recorded on it.
/// </summary>
internal sealed class BookingOrderEventHandler : OrderEventHandlerBase
{
    // Resolved when an order changes: the booking service adds notes through the order service, which calls this.
    private readonly IServiceProvider _serviceProvider;

    public BookingOrderEventHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    private BookingService Bookings
        => _serviceProvider.GetRequiredService<BookingService>();

    public override async Task CreatedAsync(OrderCreatedContext context, CancellationToken cancellationToken = default)
    {
        if (await Bookings.BookAsync(context.Order, cancellationToken) is { } problem)
        {
            context.Refuse(problem);
        }
    }

    // A booking paid after its hold ran out, whose dates are full now, is reported so staff are told.
    public override Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
        => Bookings.ConfirmPaidAsync(context.Order, context.ReportOversold, cancellationToken);

    public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        => Bookings.ReleaseOrderAsync(context.Order, BookingStatus.Canceled, cancellationToken);

    public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        => Bookings.ReportRefundAsync(context.Order, context.Refund, cancellationToken);

    public override Task LinesChangedAsync(OrderLinesChangedContext context, CancellationToken cancellationToken = default)
        => Bookings.RebookAsync(context.Order, context.Refuse, cancellationToken);
}
