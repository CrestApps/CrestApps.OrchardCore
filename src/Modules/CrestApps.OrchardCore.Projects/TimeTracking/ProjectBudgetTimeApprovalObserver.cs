using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Checks the budget thresholds of the projects a period's time was logged on once the period is approved or posted. The
/// check runs after the approval's unit of work, so it never commits inside it.
/// </summary>
internal sealed class ProjectBudgetTimeApprovalObserver : ITimeApprovalObserver
{
    private readonly ITimeTrackerService _time;

    public ProjectBudgetTimeApprovalObserver(ITimeTrackerService time)
    {
        _time = time;
    }

    public async Task OnChangedAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken = default)
    {
        if (approval is null || action is not (TimeApprovalActions.Approved or TimeApprovalActions.Posted))
        {
            return;
        }

        var entries = await _time.ListAsync(new TimeEntryQuery
        {
            UserIds = [approval.UserId],
            FromUtc = approval.PeriodStartUtc,
            ToUtc = approval.PeriodEndUtc,
            Source = ProjectsConstants.TimeSource,
        }, cancellationToken);
        if (entries.Count == 0)
        {
            return;
        }

        ShellScope.AddDeferredTask(async scope =>
        {
            var projectIds = await ProjectTimeEntries.ProjectIdsOfAsync(entries, scope.ServiceProvider.GetRequiredService<ProjectTaskStore>(), CancellationToken.None);
            var budgets = scope.ServiceProvider.GetRequiredService<IProjectBudgetService>();

            foreach (var projectId in projectIds)
            {
                await budgets.CheckThresholdsAsync(projectId);
            }
        });
    }

    public Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
