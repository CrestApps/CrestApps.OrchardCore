using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Starts workflows from billing review and gives workflows its tasks, when Workflows is on.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class BillingReviewWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IBillingReviewObserver, BillingReviewWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillingPostingRule>, BillingPostingRuleWorkflowHandler>());

        services.AddActivity<BillableItemsReviewedEvent, InvoiceEventDisplayDriver<BillableItemsReviewedEvent>>();
        services.AddActivity<BillingPostedEvent, InvoiceEventDisplayDriver<BillingPostedEvent>>();
        services.AddActivity<BillingPostingRuleChangedEvent, InvoiceEventDisplayDriver<BillingPostingRuleChangedEvent>>();
        services.AddActivity<ApproveBillableItemsTask, BillingReviewTaskDisplayDriver<ApproveBillableItemsTask>>();
        services.AddActivity<MarkBillableItemsNonBillableTask, BillingReviewTaskDisplayDriver<MarkBillableItemsNonBillableTask>>();
        services.AddActivity<DeferBillableItemsTask, BillingReviewTaskDisplayDriver<DeferBillableItemsTask>>();
        services.AddActivity<PostBillingTask, BillingReviewTaskDisplayDriver<PostBillingTask>>();
    }
}
