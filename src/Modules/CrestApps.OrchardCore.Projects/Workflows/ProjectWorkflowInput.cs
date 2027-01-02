using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// The input the project events start workflows with: ids and the fields that describe the record, never money.
/// </summary>
internal static class ProjectWorkflowInput
{
    public static Dictionary<string, object> Of(Project project)
        => new()
        {
            ["ProjectId"] = project.ItemId,
            ["Number"] = project.Number,
            ["Name"] = project.Name,
            ["AccountId"] = project.AccountId,
            ["ManagerUserId"] = project.ManagerUserId,
            ["Status"] = project.Status.ToString(),
        };

    public static Dictionary<string, object> Of(ProjectTask task)
        => new()
        {
            ["ProjectId"] = task.ProjectId,
            ["TaskId"] = task.ItemId,
            ["Number"] = task.Number,
            ["Title"] = task.Title,
            ["Status"] = task.Status.ToString(),
            ["AssigneeUserId"] = task.AssigneeUserId,
            ["IsMilestone"] = task.IsMilestone,
        };
}
