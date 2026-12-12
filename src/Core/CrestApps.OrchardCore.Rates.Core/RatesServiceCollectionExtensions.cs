using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Rates.
/// </summary>
public static class RatesCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores, managers and handlers of work roles and rate cards.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRatesCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<WorkRoleStore>();
        services.TryAddScoped<ICatalog<WorkRole>>(provider => provider.GetRequiredService<WorkRoleStore>());
        services.TryAddScoped<WorkRoleManager>();
        services.TryAddScoped<IWorkRoleManager>(provider => provider.GetRequiredService<WorkRoleManager>());
        services.TryAddScoped<ICatalogManager<WorkRole>>(provider => provider.GetRequiredService<WorkRoleManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleHandler>());

        return services;
    }
}
