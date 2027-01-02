using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Describes the billing review workflow activities to CrestApps Recipes.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class BillingReviewWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<BillableItemsReviewedEventSchema>()
            .AddWorkflowActivitySchema<BillingPostedEventSchema>()
            .AddWorkflowActivitySchema<BillingPostingRuleChangedEventSchema>()
            .AddWorkflowActivitySchema<ApproveBillableItemsTaskSchema>()
            .AddWorkflowActivitySchema<MarkBillableItemsNonBillableTaskSchema>()
            .AddWorkflowActivitySchema<DeferBillableItemsTaskSchema>()
            .AddWorkflowActivitySchema<PostBillingTaskSchema>();
    }
}
