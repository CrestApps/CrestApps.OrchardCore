using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Eft;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core;

/// <summary>
/// Registers the services of Direct Deposit (EFT, Canada).
/// </summary>
public static class EftOriginationCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the rules of EFT originators, the EFT file writer and the provider that sends batches as EFT files.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEftOriginationCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogs().AddCatalogManagers();
        services.AddEftCore();
        services.AddNumberSequence();
        services.AddDisbursementProvider<Cpa005DisbursementProvider>();
        services.AddBankAccountUsage<EftOriginationBankAccountUsage>();

        return services;
    }
}
