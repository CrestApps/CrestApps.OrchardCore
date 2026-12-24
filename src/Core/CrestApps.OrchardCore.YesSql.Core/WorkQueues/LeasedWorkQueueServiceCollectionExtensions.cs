using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using YesSql.Indexes;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers leased work queues.
/// </summary>
public static class LeasedWorkQueueServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="ILeasedWorkQueue{T}"/> of a work item type on the shared <see cref="LeasedWorkItemIndex"/>,
    /// and the index provider that maps the type to it. The feature's migration creates the index table of the
    /// collection with <see cref="LeasedWorkItemIndexSchema.CreateAsync"/>.
    /// </summary>
    /// <typeparam name="T">The work item type.</typeparam>
    /// <param name="services">The tenant's services.</param>
    /// <param name="configure">Sets the collection, the attempts and whether completed items are removed.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddLeasedWorkQueue<T>(this IServiceCollection services, Action<LeasedWorkQueueOptions> configure)
        where T : CatalogItem, ILeasedWorkItem
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.Configure<LeasedWorkQueueOptions<T>>(options => configure(options));
        services.TryAddScoped<ILeasedWorkQueue<T>, LeasedWorkQueue<T>>();
        services.AddSingleton<IIndexProvider>(serviceProvider =>
            new LeasedWorkItemIndexProvider<T>(serviceProvider.GetRequiredService<IOptions<LeasedWorkQueueOptions<T>>>().Value.CollectionName));

        return services;
    }

    /// <summary>
    /// Adds a <see cref="LeasedWorkRunner{T}"/> that drains the queue of <typeparamref name="T"/> with a handler. Add the
    /// queue itself with <see cref="AddLeasedWorkQueue{T}"/>, and a background task that calls
    /// <see cref="LeasedWorkRunner{T}.RunDueAsync"/>.
    /// </summary>
    /// <typeparam name="T">The work item type.</typeparam>
    /// <typeparam name="THandler">What does the work.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets how the queue is drained; optional.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddLeasedWorkRunner<T, THandler>(this IServiceCollection services, Action<LeasedWorkRunnerOptions<T>> configure = null)
        where T : CatalogItem, ILeasedWorkItem
        where THandler : class, ILeasedWorkHandler<T>
    {
        ArgumentNullException.ThrowIfNull(services);

        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.AddOptions<LeasedWorkRunnerOptions<T>>();
        services.TryAddScoped<ILeasedWorkHandler<T>, THandler>();
        services.TryAddScoped<LeasedWorkRunner<T>>();

        return services;
    }
}
