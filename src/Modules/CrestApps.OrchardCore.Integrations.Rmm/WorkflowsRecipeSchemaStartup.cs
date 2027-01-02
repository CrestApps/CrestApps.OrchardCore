using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Describes the RMM workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<RmmAlertRaisedEventSchema>()
            .AddWorkflowActivitySchema<RmmAlertClearedEventSchema>()
            .AddWorkflowActivitySchema<RmmDevicesSyncedEventSchema>()
            .AddWorkflowActivitySchema<RmmConnectionChangedEventSchema>()
            .AddWorkflowActivitySchema<RmmAccountMappingChangedEventSchema>()
            .AddWorkflowActivitySchema<SyncRmmDevicesTaskSchema>()
            .AddWorkflowActivitySchema<MapRmmOrganizationTaskSchema>();
    }
}
