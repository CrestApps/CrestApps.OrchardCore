using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Starts workflows on RMM alerts, syncs and record changes, and syncs or maps from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<RmmAlertRaisedEvent, RmmEventDisplayDriver<RmmAlertRaisedEvent>>();
        services.AddActivity<RmmAlertClearedEvent, RmmEventDisplayDriver<RmmAlertClearedEvent>>();
        services.AddActivity<RmmDevicesSyncedEvent, RmmEventDisplayDriver<RmmDevicesSyncedEvent>>();
        services.AddActivity<RmmConnectionChangedEvent, RmmEventDisplayDriver<RmmConnectionChangedEvent>>();
        services.AddActivity<RmmAccountMappingChangedEvent, RmmEventDisplayDriver<RmmAccountMappingChangedEvent>>();
        services.AddActivity<SyncRmmDevicesTask, RmmTaskDisplayDriver<SyncRmmDevicesTask>>();
        services.AddActivity<MapRmmOrganizationTask, RmmTaskDisplayDriver<MapRmmOrganizationTask>>();
        services.AddRmmObserver<RmmWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingWorkflowHandler>());
    }
}
