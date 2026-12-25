using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Parties;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the Assets services.
/// </summary>
public static class AssetsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the asset type and asset stores and managers, meter readings and the asset service.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAssetsCore(this IServiceCollection services)
    {
        services.TryAddScoped<AssetTypeStore>();
        services.TryAddScoped<AssetTypeManager>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AssetType>, AssetTypeHandler>());
        services.TryAddScoped<AssetStore>();
        services.TryAddScoped<AssetManager>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, AssetHandler>());
        services.TryAddScoped<AssetMeterReadingStore>();
        services.TryAddScoped<AssetService>();
        services.AddPartyDirectory();
        services.TryAddScoped<AssetOwnerDirectory>();
        services.TryAddScoped<AssetExpiryNotices>();

        return services;
    }

    /// <summary>
    /// Registers the software license store and manager, and keeps an asset a license is installed on from being
    /// deleted. The feature that imports licenses registers their rules (<c>SoftwareLicenseHandler</c>), so a recipe and
    /// the editor check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSoftwareLicensesCore(this IServiceCollection services)
    {
        services.TryAddScoped<SoftwareLicenseStore>();
        services.TryAddScoped<SoftwareLicenseManager>();
        services.TryAddScoped<ICatalogManager<SoftwareLicense>>(serviceProvider => serviceProvider.GetRequiredService<SoftwareLicenseManager>());
        services.AddAssetUsage<SoftwareLicenseAssetUsage>();

        return services;
    }
}
