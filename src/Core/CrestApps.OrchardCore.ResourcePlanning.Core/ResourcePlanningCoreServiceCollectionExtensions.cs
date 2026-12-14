using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Resource Planning.
/// </summary>
public static class ResourcePlanningCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the work item directory, the capacity profiles, the capacity service, allocations and their access rule.
    /// Work item sources and capacity input sources are added by the modules that own what they read.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddResourcePlanningCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddCatalogManagers();
        services.AddOptions<ResourcePlanningOptions>();
        services.TryAddScoped<IWorkItemDirectory, DefaultWorkItemDirectory>();
        services.TryAddScoped<CapacityProfileStore>();
        services.TryAddScoped<ICatalog<CapacityProfile>>(provider => provider.GetRequiredService<CapacityProfileStore>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<CapacityProfile>, CapacityProfileHandler>());
        services.TryAddScoped<ICapacityService, DefaultCapacityService>();
        services.TryAddScoped<AllocationStore>();
        services.TryAddScoped<ICatalog<Allocation>>(provider => provider.GetRequiredService<AllocationStore>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICapacityDemandSource, AllocationDemandSource>());
        services.TryAddScoped<IResourcePlanningAccessService, DefaultResourcePlanningAccessService>();
        services.TryAddScoped<IAllocationService, DefaultAllocationService>();

        return services;
    }
}
