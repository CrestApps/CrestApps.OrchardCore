using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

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
