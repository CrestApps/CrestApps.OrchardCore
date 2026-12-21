using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// Starts the Follow-up Due Event when a step is due, once per step: after the step was recorded as sent when its kind
/// has a handler, and as the way the step is sent when its kind has none.
/// </summary>
internal sealed class FollowUpsWorkflowObserver : IFollowUpObserver
{
    private readonly IServiceProvider _serviceProvider;

    public FollowUpsWorkflowObserver(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default)
    {
        if (change.Kind != FollowUpChangeKind.StepDue || change.Step is null)
        {
            return;
        }

        await _serviceProvider.GetRequiredService<IWorkflowManager>()
            .TriggerEventAsync(nameof(FollowUpDueEvent), Input(change), change.FollowUp.ItemId);
    }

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
