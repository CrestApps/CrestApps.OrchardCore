using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Registers what other modules add to EFT Origination.
/// </summary>
public static class EftOriginationServiceCollectionExtensions
{
    /// <summary>
    /// Registers a standard of EFT files, such as another country's.
    /// </summary>
    /// <typeparam name="TFormat">The format.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEftFileFormat<TFormat>(this IServiceCollection services)
        where TFormat : class, IEftFileFormat
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEftFileFormat, TFormat>());

        return services;
    }
}
