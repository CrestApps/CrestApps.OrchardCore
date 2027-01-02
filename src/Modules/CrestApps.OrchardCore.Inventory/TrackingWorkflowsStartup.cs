using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Starts workflows when a serial number or lot is received, changed or issued, and issues stock from a task.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TrackingWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TrackedUnitReceivedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitReceivedEvent>>();
        services.AddActivity<TrackedUnitUpdatedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitUpdatedEvent>>();
        services.AddActivity<TrackedUnitIssuedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitIssuedEvent>>();
        services.AddActivity<IssueStockTask, IssueStockTaskDisplayDriver>();
        services.TryAddScoped<TrackingWorkflowHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TrackedUnit>, TrackingWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<TrackingWorkflowHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockIssueObserver, TrackingWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<TrackingWorkflowHandler>()));
    }
}
