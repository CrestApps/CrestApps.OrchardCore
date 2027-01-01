using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Taxation.Core;

/// <summary>
/// Registers the lists of records Payroll tax updates offers.
/// </summary>
public static class ShippedTaxRecordsServiceCollectionExtensions
{
    /// <summary>
    /// Offers the records of a module's recipes on Payroll tax updates, with what differs on the site.
    /// </summary>
    /// <typeparam name="TEntry">The type of the records.</typeparam>
    /// <typeparam name="TManager">The manager of the records.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="options">What the list is.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddShippedTaxRecords<TEntry, TManager>(this IServiceCollection services, ShippedTaxRecordsOptions<TEntry> options)
        where TEntry : CatalogItem
        where TManager : class, ICatalogManager<TEntry>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddScoped<CatalogRecipeSeeder>();

        return services.AddScoped<IShippedTaxRecordSource>(serviceProvider =>
            ActivatorUtilities.CreateInstance<ShippedTaxRecordSource<TEntry>>(serviceProvider, options, serviceProvider.GetRequiredService<TManager>()));
    }
}
