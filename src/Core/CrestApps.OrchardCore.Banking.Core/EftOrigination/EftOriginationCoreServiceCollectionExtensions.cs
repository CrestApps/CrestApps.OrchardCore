using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Formats;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Eft;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core;

/// <summary>
/// Registers the services of EFT Origination.
/// </summary>
public static class EftOriginationCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers EFT originators, the service that makes files and the built-in formats.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEftOriginationCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogs().AddCatalogManagers();
        services.AddEftCore();
        services.AddNumberSequence();
        services.AddEftFileFormat<Cpa005FileFormat>();
        services.TryAddScoped<IEftFileService, EftFileService>();
        services.AddBankAccountUsage<EftOriginationBankAccountUsage>();

        return services;
    }

    /// <summary>
    /// Registers the provider that sends batches of disbursements as EFT files.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddDisbursementsEft(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddDisbursementProvider<EftDisbursementProvider>();

        return services;
    }
}
