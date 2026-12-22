using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core;

/// <summary>
/// Registers the ACH Origination services.
/// </summary>
public static class AchOriginationCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers originator profiles, the register of bank files, and the intake of returns and notices of change.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAchOriginationCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogs().AddCatalogManagers();
        services.AddAchCore();
        services.AddNumberSequence();
        services.AddSourceAccessService();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AchOriginatorProfile>, AchOriginatorProfileHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BankAccount>, NachaOriginSettingsUpgradeHandler>());
        services.TryAddScoped<NachaOriginSettingsUpgrade>();
        services.AddResumableStep<NachaOriginSettingsUpgradeStep>();
        services.TryAddScoped<IAchOriginatorProfileService, AchOriginatorProfileService>();
        services.TryAddScoped<IAchOriginatedFileStore, AchOriginatedFileStore>();
        services.TryAddScoped<IAchOriginatedEntryStore, AchOriginatedEntryStore>();
        services.TryAddScoped<IAchReturnItemStore, AchReturnItemStore>();
        services.TryAddScoped<IAchFileService, AchFileService>();
        services.TryAddScoped<IAchReturnService, AchReturnService>();
        services.AddBankAccountUsage<AchOriginationBankAccountUsage>();

        return services;
    }
}
