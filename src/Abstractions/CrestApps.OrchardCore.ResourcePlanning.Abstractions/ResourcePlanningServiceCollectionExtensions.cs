using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the extension points of Resource Planning.
/// </summary>
public static class ResourcePlanningServiceCollectionExtensions
{
    /// <summary>
    /// Registers a work item source: the scheduled work of a kind (project tasks, tickets, visits) that resource planning
    /// counts as demand. The module that owns the work calls it, in a startup that requires the Resource Planning
    /// feature.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="kind">The kind of work, the same as <see cref="IWorkItemSource.Kind"/>.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddWorkItemSource<TSource>(this IServiceCollection services, string kind)
        where TSource : class, IWorkItemSource
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        services.TryAddScoped<TSource>();
        services.Configure<ResourcePlanningOptions>(options => options.WorkItemSources[kind] = typeof(TSource));

        return services;
    }
}
