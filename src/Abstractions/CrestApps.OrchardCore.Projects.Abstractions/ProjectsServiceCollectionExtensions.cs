using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Registration helpers for modules that build on Projects.
/// </summary>
public static class ProjectsServiceCollectionExtensions
{
    /// <summary>
    /// Adds a source of project costs, such as approved time at cost.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddProjectCostSource<TSource>(this IServiceCollection services)
        where TSource : class, IProjectCostSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectCostSource, TSource>());

        return services;
    }

    /// <summary>
    /// Adds a check of what keeps a project from closing.
    /// </summary>
    /// <typeparam name="TCheck">The check.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddProjectCloseCheck<TCheck>(this IServiceCollection services)
        where TCheck : class, IProjectCloseCheck
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectCloseCheck, TCheck>());

        return services;
    }

    /// <summary>
    /// Adds what tells whether a module's records point to a project or one of its tasks.
    /// </summary>
    /// <typeparam name="TUsage">The usage.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddProjectUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, IProjectUsage
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectUsage, TUsage>());

        return services;
    }

    /// <summary>
    /// Adds a check of what keeps a submitted change order from being decided.
    /// </summary>
    /// <typeparam name="TCheck">The check.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddChangeOrderDecisionCheck<TCheck>(this IServiceCollection services)
        where TCheck : class, IChangeOrderDecisionCheck
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IChangeOrderDecisionCheck, TCheck>());

        return services;
    }

    /// <summary>
    /// Adds a check of what keeps a draft change order from being submitted.
    /// </summary>
    /// <typeparam name="TCheck">The check.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddChangeOrderSubmitCheck<TCheck>(this IServiceCollection services)
        where TCheck : class, IChangeOrderSubmitCheck
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IChangeOrderSubmitCheck, TCheck>());

        return services;
    }

    /// <summary>
    /// Adds an observer of projects.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddProjectObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IProjectObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectObserver, TObserver>());

        return services;
    }
}
