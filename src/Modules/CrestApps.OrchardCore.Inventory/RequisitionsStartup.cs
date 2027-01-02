using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Inventory;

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
        services.AddAdminLists();
        services.AddScoped<PurchaseRequisitionEditor>();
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
