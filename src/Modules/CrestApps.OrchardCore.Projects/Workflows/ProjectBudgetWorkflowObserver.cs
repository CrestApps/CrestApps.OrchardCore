using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts the budget, baseline and change order events once each change is saved. Amounts are never in the input.
/// </summary>
internal sealed class ProjectBudgetWorkflowObserver : IProjectObserver
{
    public Task OnBudgetThresholdReachedAsync(Project project, int percent, ProjectBudgetSummary summary, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["Percent"] = percent;
        ProjectsWorkflowTrigger.Trigger(nameof(BudgetThresholdReachedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnBaselineCapturedAsync(Project project, ProjectBaseline baseline, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["BaselineId"] = baseline.Id;
        input["BaselineName"] = baseline.Name;
        ProjectsWorkflowTrigger.Trigger(nameof(BaselineCapturedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        if (changeOrder.Status == ChangeOrderStatus.Applied)
        {
            ProjectsWorkflowTrigger.Trigger(nameof(ChangeOrderApprovedEvent), new Dictionary<string, object>
            {
                ["ProjectId"] = changeOrder.ProjectId,
                ["ChangeOrderId"] = changeOrder.ItemId,
                ["Number"] = changeOrder.Number,
                ["Title"] = changeOrder.Title,
                ["DecidedBy"] = changeOrder.DecidedBy,
            }, changeOrder.ItemId);
        }

        return Task.CompletedTask;
    }
}
