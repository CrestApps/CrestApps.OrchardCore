using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// The Audit Trail events of the inventory documents (PSA lane hardening-2, gap G6): purchase requisitions and
/// purchase orders added, changed, moved to another status or removed.
/// </summary>
internal sealed class InventoryAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Inventory";
    public const string RequisitionCreated = "PurchaseRequisitionCreated";
    public const string RequisitionUpdated = "PurchaseRequisitionUpdated";
    public const string RequisitionDeleted = "PurchaseRequisitionDeleted";
    public const string RequisitionStatusChanged = "PurchaseRequisitionStatusChanged";
    public const string OrderCreated = "PurchaseOrderCreated";
    public const string OrderUpdated = "PurchaseOrderUpdated";
    public const string OrderDeleted = "PurchaseOrderDeleted";
    public const string OrderStatusChanged = "PurchaseOrderStatusChanged";

    public void Configure(AuditTrailOptions options)
    {
        options.For<InventoryAuditTrailEvents>(CategoryName, S => S["Inventory"])
            .WithEvent(RequisitionCreated, S => S["Purchase requisition added"], S => S["Someone added a purchase requisition."], enableByDefault: true)
            .WithEvent(RequisitionUpdated, S => S["Purchase requisition changed"], S => S["A purchase requisition or its lines changed."], enableByDefault: true)
            .WithEvent(RequisitionDeleted, S => S["Purchase requisition removed"], S => S["Someone removed a purchase requisition."], enableByDefault: true)
            .WithEvent(RequisitionStatusChanged, S => S["Purchase requisition status changed"], S => S["A purchase requisition was submitted, ordered, received, delivered or canceled."], enableByDefault: true)
            .WithEvent(OrderCreated, S => S["Purchase order added"], S => S["Someone added a purchase order."], enableByDefault: true)
            .WithEvent(OrderUpdated, S => S["Purchase order changed"], S => S["A purchase order or its lines changed."], enableByDefault: true)
            .WithEvent(OrderDeleted, S => S["Purchase order removed"], S => S["Someone removed a purchase order."], enableByDefault: true)
            .WithEvent(OrderStatusChanged, S => S["Purchase order status changed"], S => S["A purchase order was ordered, received or canceled."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of a purchase requisition or purchase order event.
/// </summary>
public sealed class InventoryDocumentAuditData
{
    /// <summary>Gets or sets the document's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the requisition's title or the order's supplier.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the status before the change, for a status change.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the document's currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the document's total cost, in its currency.</summary>
    public decimal Total { get; set; }
}

/// <summary>
/// Writes purchase requisition changes to the Audit Trail.
/// </summary>
internal sealed class PurchaseRequisitionAuditTrailHandler : CatalogEntryHandlerBase<PurchaseRequisition>, IPurchaseRequisitionObserver
{
    private readonly InventoryAuditTrailRecorder _recorder;

    public PurchaseRequisitionAuditTrailHandler(InventoryAuditTrailRecorder recorder)
    {
        _recorder = recorder;
    }

    public override Task CreatedAsync(CreatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionCreated, context.Model, null);

    public override Task UpdatedAsync(UpdatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionUpdated, context.Model, null);

    public override Task DeletedAsync(DeletedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionDeleted, context.Model, null);

    public Task StatusChangedAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus previous, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionStatusChanged, requisition, previous.ToString());

    private Task RecordAsync(string name, PurchaseRequisition requisition, string from)
        => _recorder.RecordAsync(name, requisition.ItemId, new InventoryDocumentAuditData
        {
            Number = requisition.Number,
            Name = requisition.Title,
            From = from,
            To = requisition.Status.ToString(),
            Currency = requisition.Currency,
            Total = requisition.Lines?.Sum(line => line.Quantity * line.UnitCost) ?? 0m,
        });
}

/// <summary>
/// Writes purchase order changes to the Audit Trail: a change of status as its own event.
/// </summary>
internal sealed class PurchaseOrderAuditTrailObserver : IPurchaseOrderObserver
{
    private readonly InventoryAuditTrailRecorder _recorder;

    public PurchaseOrderAuditTrailObserver(InventoryAuditTrailRecorder recorder)
    {
        _recorder = recorder;
    }

    public Task CreatedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.OrderCreated, order, null);

    public Task UpdatedAsync(PurchaseOrder order, PurchaseOrderStatus? previous, CancellationToken cancellationToken = default)
        => previous is { } from && from != order.Status
            ? RecordAsync(InventoryAuditTrailEvents.OrderStatusChanged, order, from.ToString())
            : RecordAsync(InventoryAuditTrailEvents.OrderUpdated, order, null);

    public Task DeletedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.OrderDeleted, order, null);

    private Task RecordAsync(string name, PurchaseOrder order, string from)
        => _recorder.RecordAsync(name, order.ItemId, new InventoryDocumentAuditData
        {
            Number = order.Number,
            Name = order.Supplier,
            From = from,
            To = order.Status.ToString(),
            Currency = order.Currency,
            Total = order.Lines?.Sum(line => line.Ordered * line.UnitCost) ?? 0m,
        });
}

/// <summary>
/// Writes an inventory document event to the Audit Trail as the signed-in user.
/// </summary>
internal sealed class InventoryAuditTrailRecorder
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public InventoryAuditTrailRecorder(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task RecordAsync(string name, string itemId, InventoryDocumentAuditData data)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<InventoryDocumentAuditData>(
            name,
            InventoryAuditTrailEvents.CategoryName,
            itemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            data));
    }
}

/// <summary>
/// Records purchase order changes in the Audit Trail when it is on.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class PurchaseOrdersAuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Transient<IConfigureOptions<AuditTrailOptions>, InventoryAuditTrailEvents>());
        services.TryAddScoped<InventoryAuditTrailRecorder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderObserver, PurchaseOrderAuditTrailObserver>());
    }
}

/// <summary>
/// Records purchase requisition changes in the Audit Trail when it is on.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class RequisitionsAuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Transient<IConfigureOptions<AuditTrailOptions>, InventoryAuditTrailEvents>());
        services.TryAddScoped<InventoryAuditTrailRecorder>();
        services.TryAddScoped<PurchaseRequisitionAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PurchaseRequisition>, PurchaseRequisitionAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseRequisitionObserver, PurchaseRequisitionAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionAuditTrailHandler>()));
    }
}
