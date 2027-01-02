using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Workflows;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Starts workflows when capacity profiles and allocations change, and books, moves, confirms and releases allocations and
/// sets a person's contract from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<CapacityProfileChangedEvent, ResourcePlanningEventDisplayDriver<CapacityProfileChangedEvent>>();
        services.AddActivity<SetCapacityContractTask, ResourcePlanningTaskDisplayDriver<SetCapacityContractTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<CapacityProfile>, CapacityProfileWorkflowHandler>());
        services.AddActivity<AllocationBookedEvent, ResourcePlanningEventDisplayDriver<AllocationBookedEvent>>();
        services.AddActivity<AllocationChangedEvent, ResourcePlanningEventDisplayDriver<AllocationChangedEvent>>();
        services.AddActivity<AllocationReleasedEvent, ResourcePlanningEventDisplayDriver<AllocationReleasedEvent>>();
        services.AddActivity<AllocationDeletedEvent, ResourcePlanningEventDisplayDriver<AllocationDeletedEvent>>();
        services.AddActivity<OverallocationDetectedEvent, ResourcePlanningEventDisplayDriver<OverallocationDetectedEvent>>();
        services.AddActivity<BookAllocationTask, ResourcePlanningTaskDisplayDriver<BookAllocationTask>>();
        services.AddActivity<MoveAllocationTask, ResourcePlanningTaskDisplayDriver<MoveAllocationTask>>();
        services.AddActivity<ConfirmAllocationTask, ResourcePlanningTaskDisplayDriver<ConfirmAllocationTask>>();
        services.AddActivity<ReleaseAllocationTask, ResourcePlanningTaskDisplayDriver<ReleaseAllocationTask>>();
        services.AddResourcePlanningObserver<AllocationWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationWorkflowHandler>());
    }
}
