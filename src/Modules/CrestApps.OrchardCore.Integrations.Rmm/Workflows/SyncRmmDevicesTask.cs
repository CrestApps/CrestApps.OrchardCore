using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Syncs a connection's devices now.
/// </summary>
public sealed class SyncRmmDevicesTask : RmmTaskActivity<SyncRmmDevicesTask>
{
    private readonly IRmmSyncService _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncRmmDevicesTask"/> class.
    /// </summary>
    public SyncRmmDevicesTask(IRmmSyncService sync, RmmConnectionStore connections, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SyncRmmDevicesTask> stringLocalizer)
        : base(connections, expressionEvaluator, stringLocalizer)
    {
        _sync = sync;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Sync RMM Devices"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await FindConnectionAsync(workflowContext) is not { } connection)
        {
            return Outcome("NotFound");
        }

        var result = await _sync.SyncAsync(connection);

        if (!result.Succeeded)
        {
            workflowContext.LastResult = result.Error;

            return Outcome("Refused");
        }

        workflowContext.LastResult = result.Devices.Count;

        return Outcome("Done");
    }
}
