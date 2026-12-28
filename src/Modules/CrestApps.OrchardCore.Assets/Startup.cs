using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Assets.BackgroundTasks;
using CrestApps.OrchardCore.Assets.ContentTransfer;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Drivers;
using CrestApps.OrchardCore.Assets.Fleet;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Navigation;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Owners;
using CrestApps.OrchardCore.Assets.Relationships;
using CrestApps.OrchardCore.Assets.Reports;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Assets.Software;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using OrchardCore.BackgroundTasks;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;
using CrestApps.OrchardCore.Assets.ViewModels;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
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
/// Tells the people who manage assets that a warranty ends soon, as a kind of follow-up.
/// </summary>
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class FollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetExpiryFollowUps();
        services.AddFollowUpKind<AssetWarrantyFollowUpHandler>(AssetsConstants.FollowUpKinds.WarrantyEnding, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Asset warranty ending");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Tells the people who manage assets that a warranty ends soon. The days are counted from 90 days before the warranty's last day: 60 tells them 30 days before it, 90 on the day itself.");
            kind.DefaultOffsets = [.. AssetExpiryScheduler.DefaultOffsets];
        });
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, AssetWarrantyFollowUpTrigger>());
        services.AddTimelineAccessProvider<AssetTimelineAccess>();
        services.AddResumableStep<AssetWarrantyFollowUpsStep>();
        services.AddDataMigration<AssetWarrantyFollowUpsMigrations>();
    }
}

/// <summary>
/// Tells the people who manage assets that a software license expires soon, as a kind of follow-up.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class SoftwareFollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetExpiryFollowUps();
        services.AddFollowUpKind<SoftwareLicenseFollowUpHandler>(AssetsConstants.FollowUpKinds.SoftwareLicenseExpiring, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<SoftwareFollowUpsStartup>("Software license expiring");
            kind.Description = LocalizationSource.Create<SoftwareFollowUpsStartup>("Tells the people who manage assets that a software license expires soon. The days are counted from 90 days before the license's last day: 60 tells them 30 days before it, 90 on the day itself.");
            kind.DefaultOffsets = [.. AssetExpiryScheduler.DefaultOffsets];
        });
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseFollowUpTrigger>());
        services.AddRecordSource<SoftwareLicenseRecordSource>();
        services.AddTimelineAccessProvider<SoftwareLicenseTimelineAccess>();
        services.AddResumableStep<SoftwareLicenseFollowUpsStep>();
        services.AddDataMigration<SoftwareLicenseFollowUpsMigrations>();
    }
}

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

/// <summary>
/// Imports software licenses with a recipe step and exports them with a deployment step.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class SoftwareRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<SoftwareLicensesRecipeStep>();
}

/// <summary>
/// Exports software licenses with a deployment step.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class SoftwareDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<SoftwareLicensesDeploymentSource, SoftwareLicensesDeploymentStep, SoftwareLicensesDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the software license recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SoftwareRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, SoftwareLicensesRecipeStepSchema>();
        services.AddDeploymentStepSchema<SoftwareLicensesDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when a software license is created, changed, deleted or about to expire, and when a warranty is
/// about to end, and installs a license on an asset from a task.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class SoftwareWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<SoftwareLicenseCreatedEvent, AssetEventDisplayDriver<SoftwareLicenseCreatedEvent>>();
        services.AddActivity<SoftwareLicenseUpdatedEvent, AssetEventDisplayDriver<SoftwareLicenseUpdatedEvent>>();
        services.AddActivity<SoftwareLicenseDeletedEvent, AssetEventDisplayDriver<SoftwareLicenseDeletedEvent>>();
        services.AddActivity<SoftwareLicenseExpiringEvent, AssetEventDisplayDriver<SoftwareLicenseExpiringEvent>>();
        services.AddActivity<AssetWarrantyExpiringEvent, AssetEventDisplayDriver<AssetWarrantyExpiringEvent>>();
        services.AddActivity<AssignSoftwareLicenseTask, AssignSoftwareLicenseTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAssetExpiryObserver, AssetExpiryWorkflowObserver>());
    }
}

/// <summary>
/// Describes the software license workflow activities to CrestApps Recipes.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class SoftwareWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<SoftwareLicenseCreatedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseUpdatedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseDeletedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseExpiringEventSchema>()
            .AddWorkflowActivitySchema<AssetWarrantyExpiringEventSchema>()
            .AddWorkflowActivitySchema<AssignSoftwareLicenseTaskSchema>();
}

/// <summary>
/// Exposes the assets and software licenses as the Assets data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<AssetsReportDataSource>()
            .AddScoped<IAssetsReportDataSet, AssetRegisterDataSet>();
}

/// <summary>
/// Adds the software licenses to the Assets data source.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class SoftwareDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IAssetsReportDataSet, SoftwareLicensesDataSet>();
}

/// <summary>
/// Registers Asset Discovery: the upsert of discovered devices by external key, and the hourly run of the discovery
/// sources other modules register.
/// </summary>
[Feature(AssetsConstants.Features.Discovery)]
public sealed class DiscoveryStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IAssetDiscoveryService, AssetDiscoveryService>();
        services.AddSingleton<IBackgroundTask, AssetDiscoveryBackgroundTask>();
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

/// <summary>
/// Lets assets be imported from a file through ContentTransfer, such as the configuration items of the system a provider
/// moves from.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<AssetsImportTarget>();
    }
}
