using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Registers ticket AI source providers.
/// </summary>
public static class TicketAISourceProviderServiceCollectionExtensions
{
    /// <summary>
    /// Adds a source provider.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTicketAISourceProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, ITicketAISourceProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketAISourceProvider, TProvider>());

        return services;
    }
}
