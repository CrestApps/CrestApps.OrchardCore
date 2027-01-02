using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Registers suggestion observers.
/// </summary>
public static class AISuggestionObserverServiceCollectionExtensions
{
    /// <summary>
    /// Adds an observer of suggestions.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAISuggestionObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IAISuggestionObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAISuggestionObserver, TObserver>());

        return services;
    }
}
