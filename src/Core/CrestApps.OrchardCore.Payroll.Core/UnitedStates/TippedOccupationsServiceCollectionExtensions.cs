using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Registers the tipped occupations.
/// </summary>
public static class TippedOccupationsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the store and the manager.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTippedOccupationsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<TippedOccupationStore>();
        services.TryAddScoped<ITippedOccupationManager, TippedOccupationManager>();
        services.TryAddScoped<ICatalogManager<TippedOccupation>>(serviceProvider => serviceProvider.GetRequiredService<ITippedOccupationManager>());

        return services;
    }
}
