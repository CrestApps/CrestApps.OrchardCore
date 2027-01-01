using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Registers the tax agencies and holidays.
/// </summary>
public static class TaxAgenciesServiceCollectionExtensions
{
    /// <summary>
    /// Registers them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTaxAgenciesCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<TaxHolidayStore>();
        services.TryAddScoped<ITaxHolidayManager, TaxHolidayManager>();
        services.TryAddScoped<ICatalogManager<TaxHoliday>>(serviceProvider => serviceProvider.GetRequiredService<ITaxHolidayManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxHoliday>, TaxHolidayHandler>());
        services.TryAddScoped<TaxAgencyStore>();
        services.TryAddScoped<ITaxAgencyManager, TaxAgencyManager>();
        services.TryAddScoped<ICatalogManager<TaxAgency>>(serviceProvider => serviceProvider.GetRequiredService<ITaxAgencyManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxAgency>, TaxAgencyHandler>());

        return services;
    }
}
