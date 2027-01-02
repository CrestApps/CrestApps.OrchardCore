using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Registers suggestion kinds.
/// </summary>
public static class AISuggestionKindServiceCollectionExtensions
{
    /// <summary>
    /// Adds a suggestion kind, also as itself.
    /// </summary>
    /// <typeparam name="TKind">The kind.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAISuggestionKind<TKind>(this IServiceCollection services)
        where TKind : class, IAISuggestionKind
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<TKind>();
        services.AddScoped<IAISuggestionKind>(provider => provider.GetRequiredService<TKind>());

        return services;
    }
}
