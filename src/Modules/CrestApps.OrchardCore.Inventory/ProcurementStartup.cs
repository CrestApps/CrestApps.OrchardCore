using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Inventory.Recipes;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using CrestApps.OrchardCore.Inventory.Suppliers;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PageSections;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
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
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Suppliers as accounts (plan M16): the Supplier part on the Account type and its tab, the supplier directory purchase
/// orders and requisitions pick suppliers from, when the Accounts feature is on.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature)]
public sealed class SuppliersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<SupplierPart>()
            .UseDisplayDriver<SupplierPartDisplayDriver>()
            .UseDisplayDriver<SupplierPriceListDisplayDriver>()
            .AddHandler<SupplierPriceListContentHandler>();
        services.AddIndexProvider<SupplierIndexProvider>();
        services.AddDataMigration<SupplierMigrations>();
        services.AddScoped<ISupplierDirectory, SupplierDirectory>();

        // Supplier price lists (plan M16 (6)), edited on the Supplier tab and read when purchase lines are added.
        services.AddSupplierPriceListsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SupplierPriceList>, SupplierPriceListHandler>());
        services.AddIndexProvider<SupplierPriceListIndexProvider>();
        services.AddDataMigration<SupplierPriceListMigrations>();
        services.AddPageSection(AccountPageTabs.PageName, SupplierPartDisplayDriver.Tab, LocalizationSource.Create<SuppliersStartup>("Supplier"), "fa-solid fa-truck-field", AccountPageTabs.GetPosition(SupplierPartDisplayDriver.Tab));
    }
}

/// <summary>
/// Describes the Supplier part to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, CrestAppsRecipesConstants.Feature.Area)]
public sealed class SuppliersRecipeSchemasStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, SupplierPartSchemaDefinition>();
    }
}

/// <summary>
/// Imports supplier price lists with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.RecipesCore)]
public sealed class SupplierPricesRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<SupplierPricesRecipeStep>();
}

/// <summary>
/// Exports supplier price lists with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.Deployment)]
public sealed class SupplierPricesDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<SupplierPricesDeploymentSource, SupplierPricesDeploymentStep, SupplierPricesDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the supplier price lists recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, CrestAppsRecipesConstants.Feature.Area)]
public sealed class SupplierPricesRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, SupplierPricesRecipeStepSchema>();
        services.AddDeploymentStepSchema<SupplierPricesDeploymentStepSchema>();
    }
}

/// <summary>
/// Adds the suppliers to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class SuppliersDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IInventoryReportDataSet, SuppliersReportDataSet>();
}

/// <summary>
/// Purchase requisitions: the records, their pages under Commerce › Requisitions, their permissions, the receipt handler
/// that moves them on as stock arrives, and their record source.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
public sealed class RequisitionsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPurchaseRequisitionsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PurchaseRequisition>, PurchaseRequisitionHandler>());
        services.AddIndexProvider<PurchaseRequisitionIndexProvider>();
        services.AddDataMigration<PurchaseRequisitionMigrations>();
        services.AddPermissionProvider<RequisitionPermissionsProvider>();
        services.AddDisplayDriver<PurchaseRequisition, PurchaseRequisitionDisplayDriver>();
        services.AddDisplayDriver<PurchaseRequisitionEditViewModel, PurchaseRequisitionEditDisplayDriver>();
        services.AddNavigationProvider<PurchaseRequisitionsAdminMenu>();
        services.AddPurchaseOrderReceiptHandler<RequisitionReceiptHandler>();
        services.AddPurchaseOrderHandler<RequisitionPurchaseOrderHandler>();
        services.AddRecordSource<PurchaseRequisitionRecordSource>();
    }
}

/// <summary>
/// Turns the hardware section of an accepted estimate into a purchase requisition, when Estimates is on.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class RequisitionEstimatesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddEstimateConversionTarget<RequisitionEstimateConversionTarget>();
}

/// <summary>
/// Starts workflows when a requisition is created, changed, deleted or moves status, and submits, orders and delivers
/// requisitions from tasks.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RequisitionWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<PurchaseRequisitionCreatedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionCreatedEvent>>();
        services.AddActivity<PurchaseRequisitionUpdatedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionUpdatedEvent>>();
        services.AddActivity<PurchaseRequisitionDeletedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionDeletedEvent>>();
        services.AddActivity<PurchaseRequisitionStatusChangedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionStatusChangedEvent>>();
        services.AddActivity<SubmitPurchaseRequisitionTask, ProcurementTaskDisplayDriver<SubmitPurchaseRequisitionTask>>();
        services.AddActivity<CreatePurchaseOrdersTask, ProcurementTaskDisplayDriver<CreatePurchaseOrdersTask>>();
        services.AddActivity<DeliverPurchaseRequisitionTask, ProcurementTaskDisplayDriver<DeliverPurchaseRequisitionTask>>();
        services.TryAddScoped<PurchaseRequisitionWorkflowHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PurchaseRequisition>, PurchaseRequisitionWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionWorkflowHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseRequisitionObserver, PurchaseRequisitionWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionWorkflowHandler>()));
    }
}

/// <summary>
/// Describes the requisition workflow activities to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class RequisitionWorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<PurchaseRequisitionCreatedEventSchema>()
            .AddWorkflowActivitySchema<PurchaseRequisitionUpdatedEventSchema>()
            .AddWorkflowActivitySchema<PurchaseRequisitionDeletedEventSchema>()
            .AddWorkflowActivitySchema<PurchaseRequisitionStatusChangedEventSchema>()
            .AddWorkflowActivitySchema<SubmitPurchaseRequisitionTaskSchema>()
            .AddWorkflowActivitySchema<CreatePurchaseOrdersTaskSchema>()
            .AddWorkflowActivitySchema<DeliverPurchaseRequisitionTaskSchema>();
}

/// <summary>
/// Imports purchase requisitions with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RequisitionRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<PurchaseRequisitionsRecipeStep>();
}

/// <summary>
/// Exports purchase requisitions with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class RequisitionDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<PurchaseRequisitionsDeploymentSource, PurchaseRequisitionsDeploymentStep, PurchaseRequisitionsDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the requisition recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RequisitionRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, PurchaseRequisitionsRecipeStepSchema>();
        services.AddDeploymentStepSchema<PurchaseRequisitionsDeploymentStepSchema>();
    }
}

/// <summary>
/// Adds the purchase requisitions and their lines to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class RequisitionDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IInventoryReportDataSet, PurchaseRequisitionsReportDataSet>()
            .AddScoped<IInventoryReportDataSet, PurchaseRequisitionLinesReportDataSet>();
}
