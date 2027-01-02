using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Registers the states' copies of Forms W-2 and 1099-NEC with e-filing.
/// </summary>
internal static class TaxBanditsStateCopiesServiceCollectionExtensions
{
    /// <summary>
    /// Adds what reads them and one kind of document for each state, because e-filing knows a document by its kind and the filing's id.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTaxBanditsStateCopies(this IServiceCollection services)
    {
        services.AddScoped<TaxBanditsStateCopiesReader>();

        foreach (var state in TaxBanditsForms.ContractorStates)
        {
            services.AddScoped<IEFileTargetProvider>(provider => ActivatorUtilities.CreateInstance<TaxBanditsStateCopiesTargetProvider>(provider, state));
        }

        return services;
    }
}
