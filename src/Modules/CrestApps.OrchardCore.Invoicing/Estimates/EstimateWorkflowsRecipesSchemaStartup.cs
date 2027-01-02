using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class EstimateWorkflowsRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<EstimateSentEventSchema>()
            .AddWorkflowActivitySchema<EstimateAcceptedEventSchema>()
            .AddWorkflowActivitySchema<EstimateDeclinedEventSchema>()
            .AddWorkflowActivitySchema<EstimateExpiredEventSchema>()
            .AddWorkflowActivitySchema<EstimateApprovalRequestedEventSchema>()
            .AddWorkflowActivitySchema<EstimateApprovalDecidedEventSchema>()
            .AddWorkflowActivitySchema<SubmitEstimateForApprovalTaskSchema>()
            .AddWorkflowActivitySchema<EstimateSectionConvertedEventSchema>()
            .AddWorkflowActivitySchema<ConvertEstimateSectionTaskSchema>();
    }
}
