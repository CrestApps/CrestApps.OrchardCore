using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts the serial number events after a unit is saved or issued, and the hold events after stock is held for a
/// demand or let go.
/// </summary>
internal sealed class TrackingWorkflowHandler : CatalogEntryHandlerBase<TrackedUnit>, IStockIssueObserver, IStockReservationObserver
{
    public override Task CreatedAsync(CreatedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
        => TriggerAsync(InventoryConstants.Events.TrackedUnitReceived, context.Model, issue: null);

    public override Task UpdatedAsync(UpdatedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
        => TriggerAsync(InventoryConstants.Events.TrackedUnitUpdated, context.Model, issue: null);

    public async Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default)
    {
        foreach (var unit in context.Units)
        {
            await TriggerAsync(InventoryConstants.Events.TrackedUnitIssued, unit, context.Issue);
        }
    }

    public Task ReservedAsync(StockReservation reservation, RecordRef demand, CancellationToken cancellationToken = default)
        => TriggerHoldAsync(InventoryConstants.Events.StockHeld, reservation, demand, reservation.Quantity);

    public Task ReleasedAsync(StockReservation reservation, RecordRef demand, int quantity, CancellationToken cancellationToken = default)
        => TriggerHoldAsync(InventoryConstants.Events.StockHoldReleased, reservation, demand, quantity);

    private static Task TriggerAsync(string name, TrackedUnit unit, StockIssue issue)
    {
        var input = new Dictionary<string, object>
        {
            ["UnitId"] = unit.ItemId,
            ["StockItemId"] = unit.StockItemId,
            ["Kind"] = unit.Kind.ToString(),
            ["Number"] = unit.Number,
            ["Status"] = unit.Status.ToString(),
            ["LocationId"] = unit.LocationId,
            ["Remaining"] = unit.Remaining,
            ["PurchaseOrderId"] = unit.PurchaseOrderId,
            ["AssetId"] = unit.AssetId,
            ["IssuedFor"] = issue is null || issue.IssuedFor.IsEmpty ? null : issue.IssuedFor.ToString(),
            ["AccountId"] = issue?.AccountId,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, unit.ItemId));

        return Task.CompletedTask;
    }

    private static Task TriggerHoldAsync(string name, StockReservation reservation, RecordRef demand, int quantity)
    {
        var input = new Dictionary<string, object>
        {
            ["ReservationId"] = reservation.ItemId,
            ["StockItemId"] = reservation.StockItemId,
            ["LocationId"] = reservation.LocationId,
            ["Demand"] = demand.ToString(),
            ["Quantity"] = quantity,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, reservation.ItemId));

        return Task.CompletedTask;
    }
}
