using System.Globalization;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.WorkOrders.Integrations;

/// <summary>
/// Takes parts used on a work order off their Inventory location, with the work order as the reference. A serialized
/// part, when Serial and Lot Tracking is on, leaves with its serial numbers (the ones chosen, else the units received
/// first at the location): they are issued to the work order line and its customer, and the asset each unit is becomes
/// one of the work order's assets.
/// </summary>
internal sealed class InventoryWorkOrderParts : IWorkOrderPartsService
{
    private readonly IInventoryService _inventory;
    private readonly IStockItemStore _items;
    private readonly IServiceProvider _serviceProvider;
    private readonly LinkGenerator _links;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InventoryWorkOrderParts"/> class.
    /// </summary>
    /// <param name="inventory">The inventory service.</param>
    /// <param name="items">The stock items.</param>
    /// <param name="serviceProvider">The services, for the issue of serial numbers when Serial and Lot Tracking is on.</param>
    /// <param name="links">The link generator.</param>
    /// <param name="httpContextAccessor">The current request.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InventoryWorkOrderParts(
        IInventoryService inventory,
        IStockItemStore items,
        IServiceProvider serviceProvider,
        LinkGenerator links,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<InventoryWorkOrderParts> stringLocalizer)
    {
        _inventory = inventory;
        _items = items;
        _serviceProvider = serviceProvider;
        _links = links;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<string> UseAsync(WorkOrder workOrder, WorkOrderLine line, decimal quantity, string actor, CancellationToken cancellationToken = default)
        => UseAsync(workOrder, line, quantity, null, actor, cancellationToken);

    /// <inheritdoc/>
    public async Task<string> UseAsync(WorkOrder workOrder, WorkOrderLine line, decimal quantity, IReadOnlyList<string> serialNumbers, string actor, CancellationToken cancellationToken = default)
    {
        if (quantity != decimal.Truncate(quantity))
        {
            return S["Counted parts are used in whole units."];
        }

        var serials = (serialNumbers ?? []).Where(serial => !string.IsNullOrWhiteSpace(serial)).Select(serial => serial.Trim()).ToList();

        if (await FindSerializedAsync(line, cancellationToken) is { } item)
        {
            return await IssueAsync(workOrder, line, item, (int)quantity, serials, actor, cancellationToken);
        }

        if (serials.Count > 0)
        {
            return S["{0} has no serial numbers.", line.Description];
        }

        var result = await _inventory.ConsumeAsync(line.StockItemId, line.LocationId, (int)quantity, WorkOrdersConstants.ReferenceType, workOrder.ItemId, workOrder.Number, new StockActor(null, actor), cancellationToken);

        return result.Error switch
        {
            StockChangeError.None => null,
            StockChangeError.NotEnoughAtLocation => S["There aren't {0} of {1} available there.", quantity.ToString("0", CultureInfo.CurrentCulture), line.Description],
            StockChangeError.NotFound => S["{0} isn't counted in 'Inventory'.", line.Description],
            StockChangeError.Busy => S["Someone else changed {0} at the same moment. Try again.", line.Description],
            _ => S["Inventory refused the parts."],
        };
    }

    /// <inheritdoc/>
    public async Task<string> GetSerialNumberSearchUrlAsync(WorkOrderLine line, CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null || await FindSerializedAsync(line, cancellationToken) is not { } item)
        {
            return null;
        }

        return _links.GetPathByName(httpContext, InventoryConstants.RouteNames.SerialNumberSearch, new RouteValueDictionary
        {
            ["stockItemId"] = item.ItemId,
            ["locationId"] = string.IsNullOrEmpty(line.LocationId) ? null : line.LocationId,
        });
    }

    // Serial numbers move only when Serial and Lot Tracking is on.
    private async Task<StockItem> FindSerializedAsync(WorkOrderLine line, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(line?.StockItemId) || _serviceProvider.GetService<IStockIssueService>() is null || _serviceProvider.GetService<IStockUnitTracker>() is null)
        {
            return null;
        }

        var item = await _items.FindByIdAsync(line.StockItemId, cancellationToken);

        return item?.Tracking == StockTracking.Serial ? item : null;
    }

    private async Task<string> IssueAsync(WorkOrder workOrder, WorkOrderLine line, StockItem item, int quantity, List<string> serials, string actor, CancellationToken cancellationToken)
    {
        if (serials.Count > 0 && serials.Count != quantity)
        {
            return S["Choose a serial number for each of the {0} units of {1}, or none to use the units received first.", quantity, line.Description];
        }

        var issues = _serviceProvider.GetRequiredService<IStockIssueService>();
        var result = await issues.IssueAsync(new StockIssue
        {
            StockItemId = item.ItemId,
            LocationId = line.LocationId,
            Quantity = quantity,
            SerialNumbers = serials,
            PickOldestFirst = serials.Count == 0,
            IssuedFor = new RecordRef(WorkOrdersConstants.RecordKind, workOrder.ItemId),
            LineId = line.Id,
            AccountId = workOrder.AccountId,
            UserId = workOrder.CustomerId,
            Reason = workOrder.Number,
        }, new StockActor(null, actor), cancellationToken);

        if (!result.Succeeded)
        {
            return string.Join(" ", result.Errors);
        }

        line.SerialNumbers ??= [];

        foreach (var unit in result.Units.Where(unit => unit.Kind == StockTracking.Serial))
        {
            line.SerialNumbers.Add(unit.Number);

            if (!string.IsNullOrEmpty(unit.AssetId) && !workOrder.AssetIds.Contains(unit.AssetId, StringComparer.Ordinal))
            {
                workOrder.AssetIds.Add(unit.AssetId);
            }
        }

        return null;
    }
}
