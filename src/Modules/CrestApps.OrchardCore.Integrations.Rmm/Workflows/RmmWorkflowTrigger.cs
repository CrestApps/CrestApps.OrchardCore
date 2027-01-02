using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Starts an RMM event after the current unit of work.
/// </summary>
internal static class RmmWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));

    public static Dictionary<string, object> Of(RmmAlert alert)
        => new()
        {
            ["AlertId"] = alert.ItemId,
            ["ConnectionId"] = alert.ConnectionId,
            ["AlertKey"] = alert.AlertKey,
            ["TicketId"] = alert.TicketId,
            ["AccountId"] = alert.AccountId,
            ["DeviceName"] = alert.DeviceName,
            ["Severity"] = alert.Severity,
            ["Title"] = alert.Title,
            ["Status"] = alert.Status.ToString(),
            ["Resolved"] = alert.Resolved,
        };
}
