using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

/// <summary>
/// Sends again a sync log entry that failed or waits.
/// </summary>
public sealed class RetryAccountingSyncTask : AccountingSyncTaskActivity<RetryAccountingSyncTask>
{
    private readonly IAccountingSyncService _syncService;

    public RetryAccountingSyncTask(IAccountingSyncService syncService, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RetryAccountingSyncTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _syncService = syncService;
    }

    public override LocalizedString DisplayText => S["Retry Accounting Sync"];

    public string EntryId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Retried"]), new Outcome(S["NotRetried"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(EntryId, workflowContext);

        return Outcome(!string.IsNullOrEmpty(id) && await _syncService.RetryAsync(id) ? "Retried" : "NotRetried");
    }
}
