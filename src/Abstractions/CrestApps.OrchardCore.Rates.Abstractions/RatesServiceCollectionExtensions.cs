using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Registration helpers for modules that build on Rates.
/// </summary>
public static class RatesServiceCollectionExtensions
{
    /// <summary>
    /// Registers a usage: something that tells what uses a work role or a rate card, so one in use isn't deleted.
    /// </summary>
    /// <typeparam name="TUsage">The usage.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRateUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, IRateUsage
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRateUsage, TUsage>());

        return services;
    }
}
