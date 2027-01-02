using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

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
