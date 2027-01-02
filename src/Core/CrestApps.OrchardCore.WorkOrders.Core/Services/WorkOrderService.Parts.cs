using System.Globalization;
using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <content>
/// The parts used on a work order, off the stock when Inventory is on.
/// </content>
public sealed partial class WorkOrderService
{
    /// <summary>
    /// Gets the address of the search of the serial numbers in stock for each line whose part is serialized, for the
    /// pickers of the work order page.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The addresses by line id.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetSerialNumberSearchUrlsAsync(WorkOrder workOrder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workOrder);

        var urls = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var line in workOrder.Lines.Where(line => line.Kind == WorkOrderLineKind.Product && !string.IsNullOrEmpty(line.StockItemId)))
        {
            foreach (var parts in _parts)
            {
                if (await parts.GetSerialNumberSearchUrlAsync(line, cancellationToken) is { Length: > 0 } url)
                {
                    urls[line.Id] = url;

                    break;
                }
            }
        }

        return urls;
    }

    /// <summary>
    /// Records parts used from a product line, taking them off the stock location when Inventory is on.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="locationId">The stock location, such as the van's.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> UsePartAsync(string id, string lineId, decimal quantity, string locationId, string actor, CancellationToken cancellationToken = default)
        => UsePartAsync(id, lineId, quantity, locationId, null, actor, cancellationToken);

    /// <summary>
    /// Records parts used from a product line, taking them off the stock location when Inventory is on, with the serial
    /// numbers of a serialized part.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="locationId">The stock location, such as the van's.</param>
    /// <param name="serialNumbers">The serial numbers of the units used, or none to use the units received first.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> UsePartAsync(string id, string lineId, decimal quantity, string locationId, IReadOnlyList<string> serialNumbers, string actor, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);
        var line = workOrder?.Lines.FirstOrDefault(item => item.Id == lineId);

        if (line is null)
        {
            return WorkOrderResult.Fail(S["The line doesn't exist."]);
        }

        if (quantity <= 0)
        {
            return WorkOrderResult.Fail(S["Enter how many were used."]);
        }

        if (!WorkOrderStatusRules.IsOpen(workOrder.Status))
        {
            return WorkOrderResult.Fail(S["Parts can't be added to a {0} work order.", workOrder.Status.Text().ToLowerInvariant()]);
        }

        if (line.Kind == WorkOrderLineKind.Product && !string.IsNullOrEmpty(line.StockItemId))
        {
            if (string.IsNullOrEmpty(locationId))
            {
                return WorkOrderResult.Fail(S["Choose where the parts came from."]);
            }

            line.LocationId = locationId;

            foreach (var parts in _parts)
            {
                // Without serial numbers, the original overload, so a parts service that only implements it is called.
                var refused = serialNumbers is { Count: > 0 }
                    ? await parts.UseAsync(workOrder, line, quantity, serialNumbers, actor, cancellationToken)
                    : await parts.UseAsync(workOrder, line, quantity, actor, cancellationToken);

                if (refused is not null)
                {
                    return WorkOrderResult.Fail(refused);
                }
            }
        }

        line.QuantityUsed += quantity;
        await NoteAsync(workOrder, actor, S["Used {0} × {1}.", quantity.ToString("0.##", CultureInfo.CurrentCulture), line.Description]);
        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }
}
