using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// Starts workflows when a snapshot is kept.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProfessionalServicesKpiSnapshotTakenEvent, ProfessionalServicesKpiSnapshotTakenEventDisplayDriver>();
        services.AddScoped<IProfessionalServicesKpiSnapshotObserver, ProfessionalServicesKpiSnapshotWorkflowObserver>();
    }
}
