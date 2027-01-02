using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Navigation;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Software;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Registers Software Licenses: the licenses, their pages, the card on an asset's page, and the asset usage that keeps
/// an asset a license is installed on.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
public sealed class SoftwareStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSoftwareLicensesCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseHandler>());
        services
            .AddIndexProvider<SoftwareLicenseIndexProvider>()
            .AddIndexProvider<SoftwareLicenseAssetIndexProvider>()
            .AddDataMigration<SoftwareLicenseMigrations>();
        services.AddDisplayDriver<SoftwareLicenseRow, SoftwareLicenseRowDisplayDriver>();
        services.AddDisplayDriver<SoftwareLicense, SoftwareLicenseDisplayDriver>();
        services.AddDisplayDriver<Asset, AssetSoftwareLicensesDisplayDriver>();
        services.AddNavigationProvider<SoftwareLicensesAdminMenu>();
    }
}
