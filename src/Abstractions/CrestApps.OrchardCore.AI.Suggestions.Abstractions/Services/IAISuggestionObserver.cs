using CrestApps.OrchardCore.AI.Suggestions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Told when a suggestion is written and when it is decided, after it is saved, such as to start workflows.
/// </summary>
public interface IAISuggestionObserver
{
    /// <summary>
    /// A model wrote a suggestion.
    /// </summary>
    /// <param name="suggestion">The suggestion.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnSuggestedAsync(AISuggestion suggestion, CancellationToken cancellationToken = default);

    /// <summary>
    /// A suggestion was accepted, rejected, applied by a rule or undone.
    /// </summary>
    /// <param name="suggestion">The suggestion, in its new state.</param>
    /// <param name="previous">The state it left.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnDecidedAsync(AISuggestion suggestion, AISuggestionStatus previous, CancellationToken cancellationToken = default);
}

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
