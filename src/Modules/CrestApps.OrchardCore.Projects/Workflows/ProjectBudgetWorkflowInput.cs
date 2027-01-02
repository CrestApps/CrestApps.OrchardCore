using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// The input of the change order events.
/// </summary>
internal static class ProjectBudgetWorkflowInput
{
    public static Task Changed(ChangeOrder changeOrder, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ChangeOrderChangedEvent), new Dictionary<string, object>
        {
            ["ProjectId"] = changeOrder.ProjectId,
            ["ChangeOrderId"] = changeOrder.ItemId,
            ["Number"] = changeOrder.Number,
            ["Title"] = changeOrder.Title,
            ["Status"] = changeOrder.Status.ToString(),
            ["Change"] = change,
        }, changeOrder.ItemId);

        return Task.CompletedTask;
    }
}
