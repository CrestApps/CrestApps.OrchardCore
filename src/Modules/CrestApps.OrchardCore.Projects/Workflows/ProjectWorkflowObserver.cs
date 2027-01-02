using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts the project events of the project life cycle once each change is saved.
/// </summary>
internal sealed class ProjectWorkflowObserver : IProjectObserver
{
    public Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["PreviousStatus"] = previous.ToString();
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectStatusChangedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["CloseOverrideReason"] = project.CloseOverrideReason;
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectClosedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(task);

        input["PreviousStatus"] = previous.ToString();
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTaskStatusChangedEvent), input, task.ItemId);

        return Task.CompletedTask;
    }

    public Task OnTaskRescheduledAsync(Project project, ProjectTask task, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(task);

        input["StartUtc"] = task.StartUtc;
        input["FinishUtc"] = task.FinishUtc;
        input["Critical"] = task.Critical;
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTaskRescheduledEvent), input, task.ItemId);

        return Task.CompletedTask;
    }

    public Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(milestone);

        input["AchievedUtc"] = milestone.AchievedUtc;
        input["BillingTrigger"] = milestone.BillingTrigger;
        ProjectsWorkflowTrigger.Trigger(nameof(MilestoneAchievedEvent), input, milestone.ItemId);

        return Task.CompletedTask;
    }
}
