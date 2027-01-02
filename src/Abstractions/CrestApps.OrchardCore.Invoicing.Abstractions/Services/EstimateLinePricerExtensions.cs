using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Registers estimate line pricers.
/// </summary>
public static class EstimateLinePricerExtensions
{
    /// <summary>
    /// Adds an estimate line pricer.
    /// </summary>
    /// <typeparam name="TPricer">The pricer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEstimateLinePricer<TPricer>(this IServiceCollection services)
        where TPricer : class, IEstimateLinePricer
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEstimateLinePricer, TPricer>());

        return services;
    }
}
