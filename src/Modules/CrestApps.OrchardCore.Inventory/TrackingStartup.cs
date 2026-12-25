using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The Purchasing card of a product's inventory settings: usual supplier, serial or lot tracking and the asset type of
/// delivered units, as far as the enabled features use them.
/// </summary>
[Feature(InventoryConstants.Features.Inventory)]
public sealed class ProductPurchasingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddContentPart<InventoryPart>()
            .UseDisplayDriver<InventoryPartPurchasingDisplayDriver>();
}

/// <summary>
/// Serial and lot tracking: the serial numbers and lots recorded on receipt and issue, their pages under Commerce ›
/// Serial Numbers, and the issue of stock.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
public sealed class TrackingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddStockTrackingCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TrackedUnit>, TrackedUnitHandler>());
        services.AddIndexProvider<TrackedUnitIndexProvider>();
        services.AddDataMigration<TrackedUnitMigrations>();
        services.AddDisplayDriver<TrackedUnit, TrackedUnitDisplayDriver>();
        services.AddDisplayDriver<TrackedUnitEditViewModel, TrackedUnitEditDisplayDriver>();
        services.AddNavigationProvider<TrackedUnitsAdminMenu>();
        services.AddOptions<SerialNumberSearchOptions>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddSerialNumberSearchEndpoint();
}

/// <summary>
/// Makes serialized units delivered to a customer into assets, linked to the requisition, order or work order they were
/// delivered for, when Assets is on.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(AssetsConstants.Features.Assets)]
public sealed class TrackingAssetsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddStockIssueObserver<AssetDeliveryObserver>();
        services.AddRecordLinks();
        services.AddRecordLinkKind(InventoryConstants.LinkKinds.ProcuredBy, InventoryConstants.LinkKinds.Procured, LocalizationSource.Create<TrackingAssetsStartup>("Procured by"), LocalizationSource.Create<TrackingAssetsStartup>("Procured"));
        services.AddRecordLinkKind(InventoryConstants.LinkKinds.DeliveredBy, InventoryConstants.LinkKinds.Delivered, LocalizationSource.Create<TrackingAssetsStartup>("Delivered by"), LocalizationSource.Create<TrackingAssetsStartup>("Delivered"));
    }
}

/// <summary>
/// Starts workflows when a serial number or lot is received, changed or issued, and issues stock from a task.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TrackingWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TrackedUnitReceivedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitReceivedEvent>>();
        services.AddActivity<TrackedUnitUpdatedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitUpdatedEvent>>();
        services.AddActivity<TrackedUnitIssuedEvent, Procurement.ProcurementEventDisplayDriver<TrackedUnitIssuedEvent>>();
        services.AddActivity<IssueStockTask, IssueStockTaskDisplayDriver>();
        services.TryAddScoped<TrackingWorkflowHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TrackedUnit>, TrackingWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<TrackingWorkflowHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockIssueObserver, TrackingWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<TrackingWorkflowHandler>()));
    }
}

/// <summary>
/// Describes the tracking workflow activities to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TrackingWorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TrackedUnitReceivedEventSchema>()
            .AddWorkflowActivitySchema<TrackedUnitUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TrackedUnitIssuedEventSchema>()
            .AddWorkflowActivitySchema<IssueStockTaskSchema>();
}

/// <summary>
/// Imports serial numbers and lots with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TrackingRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TrackedUnitsRecipeStep>();
}

/// <summary>
/// Exports serial numbers and lots with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TrackingDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TrackedUnitsDeploymentSource, TrackedUnitsDeploymentStep, TrackedUnitsDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the serial number recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TrackingRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TrackedUnitsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TrackedUnitsDeploymentStepSchema>();
    }
}

/// <summary>
/// Adds the serial numbers and lots to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class TrackingDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IInventoryReportDataSet, TrackedUnitsReportDataSet>();
}

/// <summary>
/// Starts workflows when stock is held for a requisition or let go.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class StockHoldWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<StockHeldEvent, Procurement.ProcurementEventDisplayDriver<StockHeldEvent>>();
        services.AddActivity<StockHoldReleasedEvent, Procurement.ProcurementEventDisplayDriver<StockHoldReleasedEvent>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockReservationObserver, TrackingWorkflowHandler>());
    }
}

/// <summary>
/// Describes the stock hold workflow events to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class StockHoldWorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<StockHeldEventSchema>()
            .AddWorkflowActivitySchema<StockHoldReleasedEventSchema>();
}

/// <summary>
/// Imports the stock held for demands with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class StockHoldRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<StockHoldsRecipeStep>();
}

/// <summary>
/// Exports the stock held for demands with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class StockHoldDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<StockHoldsDeploymentSource, StockHoldsDeploymentStep, StockHoldsDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the stock hold recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class StockHoldRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, StockHoldsRecipeStepSchema>();
        services.AddDeploymentStepSchema<StockHoldsDeploymentStepSchema>();
    }
}
