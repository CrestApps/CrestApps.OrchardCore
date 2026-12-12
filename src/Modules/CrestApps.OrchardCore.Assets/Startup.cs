using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Drivers;
using CrestApps.OrchardCore.Assets.Fleet;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Navigation;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Owners;
using CrestApps.OrchardCore.Assets.Relationships;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Assets.ViewModels;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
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
            .AddDataMigration<AssetsMigrations>();

        services.AddDisplayDriver<AssetTypeRow, AssetTypeRowDisplayDriver>();
        services.AddDisplayDriver<AssetRow, AssetRowDisplayDriver>();
        services.AddDisplayDriver<Asset, AssetDisplayDriver>();
        services.AddDisplayDriver<AssetTypeEditViewModel, AssetTypeEditDisplayDriver>();
        services.AddNavigationProvider<AssetsAdminMenu>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddAssetOwnerEndpoints();
    }
}

/// <summary>
/// Lets users, the customers of the store, own assets: users are a party source (owner kind Customer, party kind User).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Users)]
public sealed class CustomerOwnersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddUserSearchService();
        services.AddPartySource<UserPartySource>();
    }
}

/// <summary>
/// Lets CRM contacts own assets, and lists them on contact and account pages.
/// </summary>
[RequireFeatures(OmnichannelConstants.Features.Managements)]
public sealed class ContactOwnersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The CRM registers contacts as a party source; this feature only needs it to be there.
        services.TryAddScoped<IOmnichannelContactTypeProvider, ContentDefinitionOmnichannelContactTypeProvider>();
        services.AddPartySource<ContactPartySource>();
        services.AddScoped<IContentDisplayDriver, ContactAssetsDisplayDriver>();
    }
}

/// <summary>
/// Registers Fleet: an Equipment calendar for each schedulable asset.
/// </summary>
[Feature(AssetsConstants.Features.Fleet)]
public sealed class FleetStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<FleetFeature>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, FleetCalendarHandler>());
    }
}

/// <summary>
/// Picks the staff member who drives a fleet vehicle by default.
/// </summary>
[Feature(AssetsConstants.Features.Fleet)]
[RequireFeatures(CrestApps.OrchardCore.Staff.StaffConstants.Features.Staff)]
public sealed class FleetDriverStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<Asset, Drivers.FleetDriverDisplayDriver>();
    }
}

/// <summary>
/// Registers van stock: an Inventory location for each asset that carries stock.
/// </summary>
[Feature(AssetsConstants.Features.Fleet)]
[RequireFeatures(InventoryConstants.Features.Inventory)]
public sealed class FleetInventoryStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, FleetStockLocationHandler>());
    }
}

/// <summary>
/// Registers Asset Relationships: the relationship kinds between configuration items and the Relationships card of an
/// asset's page with what a failure would impact.
/// </summary>
[Feature(AssetsConstants.Features.Relationships)]
public sealed class RelationshipsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordLinkKind(AssetLinkKinds.DependsOn, AssetLinkKinds.DependedOnBy, LocalizationSource.Create<RelationshipsStartup>("Depends on"), LocalizationSource.Create<RelationshipsStartup>("Needed by"));
        services.AddRecordLinkKind(AssetLinkKinds.RunsOn, AssetLinkKinds.Hosts, LocalizationSource.Create<RelationshipsStartup>("Runs on"), LocalizationSource.Create<RelationshipsStartup>("Hosts"));
        services.AddRecordLinkKind(AssetLinkKinds.ConnectedTo, AssetLinkKinds.ConnectedTo, LocalizationSource.Create<RelationshipsStartup>("Connected to"));
        services.AddRecordLinkKind(AssetLinkKinds.InstalledOn, AssetLinkKinds.HasInstalled, LocalizationSource.Create<RelationshipsStartup>("Installed on"), LocalizationSource.Create<RelationshipsStartup>("Has installed"));
        services.AddRecordLinkKind(AssetLinkKinds.Contains, AssetLinkKinds.ContainedIn, LocalizationSource.Create<RelationshipsStartup>("Contains"), LocalizationSource.Create<RelationshipsStartup>("Contained in"));
        services.AddRecordLinkKind(AssetLinkKinds.BackedUpBy, AssetLinkKinds.BacksUp, LocalizationSource.Create<RelationshipsStartup>("Backed up by"), LocalizationSource.Create<RelationshipsStartup>("Backs up"));
        services.AddDisplayDriver<Asset, AssetRelationshipsDisplayDriver>();
    }
}

/// <summary>
/// Shows an account's assets on its page. Accounts own assets through the party source the Accounts module registers.
/// </summary>
[RequireFeatures(AccountsConstants.Feature)]
public sealed class AccountOwnersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, AccountAssetsDisplayDriver>();
    }
}
