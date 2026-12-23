using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// Starts the Follow-up Due Event when a step is due, once per step: after the step was recorded as sent when its kind
/// has a handler, and as the way the step is sent when its kind has none.
/// </summary>
/// <remarks>
/// Orchard Core catches the exception of a workflow's activity and returns the workflow as faulted. For a kind without a
/// handler the step was not sent when every workflow that took it up ended so: it fails here and the queue tries it again.
/// When one of them worked, someone may have been written to, and a retry would start that one over too, so the step counts
/// as sent and the failed ones are left to an administrator. A workflow that is set to retry the activity itself is left
/// to do so, or both would.
/// </remarks>
internal sealed class FollowUpsWorkflowObserver : IFollowUpObserver
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public FollowUpsWorkflowObserver(IServiceProvider serviceProvider, ILogger<FollowUpsWorkflowObserver> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public bool SendsStepsOf(FollowUpKind kind)
        => true;

    public async Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default)
    {
        if (change.Kind != FollowUpChangeKind.StepDue || change.Step is null)
        {
            return;
        }

        var workflows = await _serviceProvider.GetRequiredService<IWorkflowManager>()
            .TriggerEventAsync(nameof(FollowUpDueEvent), Input(change), change.FollowUp.ItemId);

        if (_serviceProvider.GetRequiredService<IFollowUpKindCatalog>().Find(change.FollowUp.Kind)?.HandlerType is not null)
        {
            return;
        }

        // An idle one starts with the event for another kind of follow-up.
        var ran = workflows?.Where(workflow => workflow.Status != WorkflowStatus.Idle).ToList() ?? [];
        var failed = ran.Where(HasFailed).ToList();

        if (failed.Count == 0)
        {
            return;
        }

        var names = string.Join("', '", failed.Select(workflow => workflow.WorkflowType?.Name).Distinct());

        if (failed.Count < ran.Count)
        {
            _logger.LogError("The workflows '{Workflows}' failed on step {Step} of the follow-up {FollowUpId} ({Kind}). Another workflow handled the step, so it is not tried again.", names, change.Step.Number, change.FollowUp.ItemId, change.FollowUp.Kind);

            return;
        }

        // Kept for an administrator to look into, though the step's unit of work ends here.
        await _serviceProvider.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);

        throw new InvalidOperationException($"The workflows '{names}' failed, so step {change.Step.Number} of the follow-up was not sent.");
    }

    private static bool HasFailed(WorkflowExecutionContext workflow)
        => workflow.Status == WorkflowStatus.Faulted && workflow.Workflow?.PendingRetry is null;

    internal static Dictionary<string, object> Input(FollowUpChange change)
    {
        var followUp = change.FollowUp;
        var input = new Dictionary<string, object>
        {
            ["FollowUpId"] = followUp.ItemId,
            ["Kind"] = followUp.Kind,
            ["Subject"] = followUp.Subject.ToString(),
            ["SubjectKind"] = followUp.Subject.Kind,
            ["SubjectId"] = followUp.Subject.Id,
            ["RecipientKind"] = followUp.Recipient.Kind,
            ["RecipientId"] = followUp.Recipient.Id,
            ["Step"] = change.Step.Number,
            ["StepCount"] = followUp.Steps.Count,
            ["IsLastStep"] = change.Step.Number >= followUp.Steps.Max(step => step.Number),
            ["DueUtc"] = change.Step.DueUtc,
            ["AnchorUtc"] = followUp.AnchorUtc,
        };

        foreach (var (key, value) in followUp.Data)
        {
            input.TryAdd(key, value);
        }

        return input;
    }
}
