using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Bills a billing-trigger milestone once it is achieved, after the achievement's unit of work, and takes that back when the
/// milestone is reopened before it is invoiced.
/// </summary>
internal sealed class ProjectMilestoneBillingObserver : IProjectObserver
{
    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
    {
        var isAchieved = task.Status == ProjectTaskStatus.Completed;

        if (!(isAchieved || previous == ProjectTaskStatus.Completed) || !task.IsMilestone || !task.BillingTrigger || project.BillingMethod != ProjectBillingMethod.FixedPrice || string.IsNullOrEmpty(project.AgreementId))
        {
            return Task.CompletedTask;
        }

        var taskId = task.ItemId;

        ShellScope.AddDeferredTask(scope =>
        {
            var billing = scope.ServiceProvider.GetRequiredService<ProjectMilestoneBillingService>();

            return isAchieved ? billing.MarkBillableAsync(taskId) : billing.ReopenAsync(taskId);
        });

        return Task.CompletedTask;
    }
}
