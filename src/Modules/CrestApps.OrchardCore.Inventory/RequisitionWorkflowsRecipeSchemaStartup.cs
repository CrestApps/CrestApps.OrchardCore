using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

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
