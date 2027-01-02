using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts the Ticket Escalation Step Run event after the step's work commits.
/// </summary>
internal sealed class TicketEscalationWorkflowObserver : ITicketEscalationObserver
{
    public Task StepRunAsync(ContentItem ticket, TicketEscalationStepRun run, CancellationToken cancellationToken = default)
    {
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = run.TicketId,
            ["ChainId"] = run.ChainId,
            ["StepId"] = run.StepId,
            ["StepName"] = run.StepName,
            ["Metric"] = run.Metric,
            ["Trigger"] = run.Trigger.ToString(),
            ["NotifiedUserIds"] = string.Join(",", run.NotifiedUserIds),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(TicketEscalationStepRunEvent), input, run.TicketId));

        return Task.CompletedTask;
    }
}
