using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Resource Planning.
/// </summary>
public static class ResourcePlanningCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the work item directory.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddResourcePlanningCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<CrestApps.OrchardCore.ResourcePlanning.ResourcePlanningOptions>();
        services.TryAddScoped<IWorkItemDirectory, DefaultWorkItemDirectory>();

        return services;
    }
}
