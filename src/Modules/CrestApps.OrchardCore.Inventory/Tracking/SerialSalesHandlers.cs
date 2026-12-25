using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Moves the serial numbers of an order's serialized items with the order: an order that nobody ships (Shipping is off,
/// or it was paid at a register) hands its units over when it is paid, the units received first; an order canceled or
/// refunded with its stock put back, or returned, puts its serial numbers back in stock. The units of an order that
/// ships leave with its shipments (<see cref="SerialShipmentHandler"/>).
/// </summary>
internal sealed class SerialOrderEventHandler : OrderEventHandlerBase
{
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public SerialOrderEventHandler(IServiceProvider serviceProvider, IStringLocalizer<SerialOrderEventHandler> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override async Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
    {
        var order = context.Order;
        var shipped = _serviceProvider.GetService<IShipmentService>() is not null && string.IsNullOrEmpty(order.RegisterId);

        if (shipped || SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return;
        }

        await sales.IssueOldestAsync(order, S["Sold on order {0}.", order.OrderNumber], actor: null, cancellationToken);
    }

    public override async Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
    {
        if (context.Restock && SerialOrderSales.Find(_serviceProvider) is { } sales)
        {
            await sales.ReturnAsync(context.Order, null, null, null, null, null, S["Order {0} was canceled.", context.Order.OrderNumber], actor: null, cancellationToken);
        }
    }

    public override async Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
    {
        if (context.Restock && SerialOrderSales.Find(_serviceProvider) is { } sales)
        {
            await sales.ReturnAsync(context.Order, null, null, null, null, null, S["Order {0} was refunded.", context.Order.OrderNumber], actor: null, cancellationToken);
        }
    }

    // A return names how many units of a line came back, not which: the units of the line issued last come back.
    public override async Task ReturnedAsync(OrderReturnedContext context, CancellationToken cancellationToken = default)
    {
        if (SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return;
        }

        var actor = context.ActorId is null && context.ActorName is null ? null : new StockActor(context.ActorId, context.ActorName);

        foreach (var returned in context.Lines.Where(line => line.Restock && line.Quantity > 0))
        {
            if (await sales.FindSerializedAsync(returned.Line, cancellationToken) is not { } item)
            {
                continue;
            }

            await sales.ReturnAsync(
                context.Order,
                item.ItemId,
                returned.Line.LineId,
                null,
                returned.Quantity,
                context.LocationId,
                S["Return {0} of order {1}", context.Return.Number, context.Order.OrderNumber],
                actor,
                cancellationToken);
        }
    }
}

/// <summary>
/// The serial numbers of a shipment (plan M16): the shipment form offers a picker of the serial numbers in stock where
/// the order was sold from, a line left empty takes the units received first, each is checked before the shipment is
/// made and again before it leaves, the units are issued to the order line and the buyer when it ships, and they come
/// back to stock when the shipment is returned.
/// </summary>
internal sealed class SerialShipmentHandler : ShipmentEventHandlerBase, IShipmentSerialNumbers
{
    private readonly IServiceProvider _serviceProvider;
    private readonly LinkGenerator _links;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public SerialShipmentHandler(
        IServiceProvider serviceProvider,
        LinkGenerator links,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<SerialShipmentHandler> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _links = links;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyDictionary<string, string>> GetPickersAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var pickers = new Dictionary<string, string>(StringComparer.Ordinal);
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null || SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return pickers;
        }

        foreach (var line in order.Lines ?? [])
        {
            if (line.Quantity <= 0 || await sales.FindSerializedAsync(line, cancellationToken) is not { } item ||
                await sales.CountIssuedAsync(order, line.LineId, cancellationToken) >= line.Quantity)
            {
                continue;
            }

            pickers[line.LineId] = SerialOrderSales.SearchUrl(_links, httpContext, item, await sales.SoldFromAsync(order, item.ItemId, cancellationToken));
        }

        return pickers;
    }

    public async Task<IReadOnlyList<string>> PrepareAsync(Order order, Shipment shipment, IReadOnlyList<Shipment> others, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(shipment);

        var errors = new List<string>();

        if (SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return errors;
        }

        // Serial numbers in the order's other shipments still being packed are theirs.
        var setAside = new HashSet<string>(
            (others ?? []).Where(other => other.Status == ShipmentStatus.Pending)
                .SelectMany(other => other.Lines ?? [])
                .SelectMany(line => line.SerialNumbers ?? [])
                .Select(TrackedUnitIndexProvider.Normalize)
                .Where(number => number is not null),
            StringComparer.Ordinal);

        foreach (var line in shipment.Lines ?? [])
        {
            var orderLine = order.Lines?.FirstOrDefault(entry => entry.LineId == line.LineId);

            if (orderLine is null || await sales.FindSerializedAsync(orderLine, cancellationToken) is not { } item)
            {
                continue;
            }

            // Units handed over already, such as at the register, aren't sent again.
            if (await sales.CountIssuedAsync(order, orderLine.LineId, cancellationToken) >= orderLine.Quantity)
            {
                line.SerialNumbers = [];

                continue;
            }

            var soldFrom = await sales.SoldFromAsync(order, item.ItemId, cancellationToken);

            line.SerialNumbers = [.. (line.SerialNumbers ?? []).Where(serial => !string.IsNullOrWhiteSpace(serial)).Select(serial => serial.Trim())];

            if (line.SerialNumbers.Count == 0)
            {
                line.SerialNumbers = [.. await sales.PickOldestAsync(item, soldFrom, line.Quantity, setAside, cancellationToken)];

                if (line.SerialNumbers.Count < line.Quantity)
                {
                    errors.Add(S["Only {0} serial numbers of {1} are in stock to ship; {2} are needed.", line.SerialNumbers.Count, item.Title, line.Quantity]);

                    continue;
                }
            }
            else if (line.SerialNumbers.Count != line.Quantity)
            {
                errors.Add(S["Choose the serial numbers of the {0} units of {1} in the shipment, or none to send the units received first.", line.Quantity, item.Title]);

                continue;
            }

            errors.AddRange(await sales.CheckAsync(item, line.SerialNumbers, soldFrom, setAside, cancellationToken));

            foreach (var serial in line.SerialNumbers)
            {
                setAside.Add(TrackedUnitIndexProvider.Normalize(serial));
            }
        }

        return errors;
    }

    public override async Task ShippedAsync(ShipmentContext context)
    {
        if (SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return;
        }

        var actor = Actor();

        foreach (var line in context.Shipment.Lines ?? [])
        {
            var orderLine = context.Order.Lines?.FirstOrDefault(entry => entry.LineId == line.LineId);

            if (line.SerialNumbers is not { Count: > 0 } || orderLine is null || await sales.FindSerializedAsync(orderLine) is not { } item)
            {
                continue;
            }

            await sales.IssueAsync(context.Order, orderLine, item, line.SerialNumbers, S["Shipment {0} of order {1}", context.Shipment.Number, context.Order.OrderNumber], actor);
        }
    }

    public override async Task ReturnedAsync(ShipmentContext context)
    {
        if (SerialOrderSales.Find(_serviceProvider) is not { } sales)
        {
            return;
        }

        var actor = Actor();

        foreach (var line in context.Shipment.Lines ?? [])
        {
            if (line.SerialNumbers is not { Count: > 0 })
            {
                continue;
            }

            await sales.ReturnAsync(context.Order, null, line.LineId, line.SerialNumbers, null, null, S["Shipment {0} of order {1} came back.", context.Shipment.Number, context.Order.OrderNumber], actor);
        }
    }

    private StockActor Actor()
        => _httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? StockActor.ForUser(user) : null;
}
