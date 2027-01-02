using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Drivers;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Navigation;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Owners;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.FollowUps;
using OrchardCore.Deployment;
using CrestApps.OrchardCore.Assets.ViewModels;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Registers asset types, assets and meter readings, and their pages.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AssetsConstants.CollectionName));
        services.AddAssetsCore();
        services.AddRecordSource<AssetRecordSource>();

        // An asset other records link to (a relationship, a ticket, a change, an agreement) is retired, not deleted.
        services.AddAssetUsage<AssetRecordLinkUsage>();
        services.TryAddScoped<IAssetImpactService, AssetImpactService>();
        services.AddPermissionProvider<AssetsPermissionsProvider>();
        services
            .AddIndexProvider<AssetTypeIndexProvider>()
            .AddIndexProvider<AssetIndexProvider>()
            .AddIndexProvider<AssetMeterReadingIndexProvider>()
            .AddIndexProvider<AssetExternalKeyIndexProvider>()
            .AddDataMigration<AssetsMigrations>()
            .AddDataMigration<AssetsFeatureDependenciesMigrations>();

        services.AddDisplayDriver<AssetTypeRow, AssetTypeRowDisplayDriver>();
        services.AddDisplayDriver<AssetRow, AssetRowDisplayDriver>();
        services.AddDisplayDriver<Asset, AssetDisplayDriver>();
        services.AddDisplayDriver<Asset, AssetLifecycleDisplayDriver>();
        services.AddDisplayDriver<AssetTypeEditViewModel, AssetTypeEditDisplayDriver>();
        services.AddNavigationProvider<AssetsAdminMenu>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddAssetOwnerEndpoints();
    }
}
