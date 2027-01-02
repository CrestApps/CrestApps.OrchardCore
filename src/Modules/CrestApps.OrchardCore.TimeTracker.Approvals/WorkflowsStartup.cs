using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Starts workflows when time approvals change, and changes them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TimeApprovalChangedEvent, TimeApprovalEventDisplayDriver<TimeApprovalChangedEvent>>();
        services.AddActivity<TimeApprovalSubmittedEvent, TimeApprovalEventDisplayDriver<TimeApprovalSubmittedEvent>>();
        services.AddActivity<TimeApprovalApprovedEvent, TimeApprovalEventDisplayDriver<TimeApprovalApprovedEvent>>();
        services.AddActivity<TimeApprovalRejectedEvent, TimeApprovalEventDisplayDriver<TimeApprovalRejectedEvent>>();
        services.AddActivity<TimeApprovalRecalledEvent, TimeApprovalEventDisplayDriver<TimeApprovalRecalledEvent>>();
        services.AddActivity<TimeApprovalPostedEvent, TimeApprovalEventDisplayDriver<TimeApprovalPostedEvent>>();
        services.AddActivity<TimeEntryPostedEvent, TimeApprovalEventDisplayDriver<TimeEntryPostedEvent>>();
        services.AddActivity<SubmitTimeApprovalTask, TimeApprovalTaskDisplayDriver<SubmitTimeApprovalTask>>();
        services.AddActivity<RecallTimeApprovalTask, TimeApprovalTaskDisplayDriver<RecallTimeApprovalTask>>();
        services.AddActivity<PostTimeApprovalTask, TimeApprovalTaskDisplayDriver<PostTimeApprovalTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalObserver, TimeApprovalWorkflowObserver>());
    }
}
