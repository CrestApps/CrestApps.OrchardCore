using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Starts a Resource Planning event after the current unit of work.
/// </summary>
internal static class ResourcePlanningWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));
}
