using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class EstimateWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IEstimateObserver, EstimateWorkflowObserver>();
        services.AddActivity<EstimateSentEvent, InvoiceEventDisplayDriver<EstimateSentEvent>>();
        services.AddActivity<EstimateAcceptedEvent, InvoiceEventDisplayDriver<EstimateAcceptedEvent>>();
        services.AddActivity<EstimateDeclinedEvent, InvoiceEventDisplayDriver<EstimateDeclinedEvent>>();
        services.AddActivity<EstimateExpiredEvent, InvoiceEventDisplayDriver<EstimateExpiredEvent>>();
        services.AddActivity<EstimateApprovalRequestedEvent, InvoiceEventDisplayDriver<EstimateApprovalRequestedEvent>>();
        services.AddActivity<EstimateApprovalDecidedEvent, InvoiceEventDisplayDriver<EstimateApprovalDecidedEvent>>();
        services.AddActivity<SubmitEstimateForApprovalTask, EstimateTaskDisplayDriver<SubmitEstimateForApprovalTask>>();
        services.AddActivity<EstimateSectionConvertedEvent, InvoiceEventDisplayDriver<EstimateSectionConvertedEvent>>();
        services.AddActivity<ConvertEstimateSectionTask, EstimateTaskDisplayDriver<ConvertEstimateSectionTask>>();
    }
}
