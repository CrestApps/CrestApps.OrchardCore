using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// The project-manager approver rule of time approvals (plan M13, W7): the managers of the projects whose tasks a
/// period's time was logged on may approve it, beside the person's own manager. A person never approves their own time.
/// </summary>
internal sealed class ProjectManagerApproverSource : ITimeApprovalApproverSource
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;

    public ProjectManagerApproverSource(ProjectTaskStore tasks, ProjectStore projects)
    {
        _tasks = tasks;
        _projects = projects;
    }

    public async Task<IReadOnlyList<string>> GetApproverUserIdsAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        var taskIds = ProjectTimeEntries.TaskIdsOf(entries);

        if (taskIds.Count == 0)
        {
            return [];
        }

        var projectIds = (await _tasks.GetAsync(taskIds, cancellationToken)).Select(task => task.ProjectId).Distinct(StringComparer.Ordinal).ToList();
        var projects = await _projects.GetAsync(projectIds, cancellationToken);

        return [.. projects
            .Select(project => project.ManagerUserId)
            .Where(userId => !string.IsNullOrEmpty(userId) && !string.Equals(userId, approval.UserId, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)];
    }
}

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
        var taskIds = ProjectTimeEntries.TaskIdsOf(entries);

        if (taskIds.Count == 0)
        {
            return;
        }

        ShellScope.AddDeferredTask(async scope =>
        {
            var tasks = await scope.ServiceProvider.GetRequiredService<ProjectTaskStore>().GetAsync(taskIds);
            var budgets = scope.ServiceProvider.GetRequiredService<IProjectBudgetService>();

            foreach (var projectId in tasks.Select(task => task.ProjectId).Distinct(StringComparer.Ordinal))
            {
                await budgets.CheckThresholdsAsync(projectId);
            }
        });
    }

    public Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Reads the project tasks of time entries.
/// </summary>
internal static class ProjectTimeEntries
{
    public static List<string> TaskIdsOf(IEnumerable<TimeEntry> entries)
        => [.. (entries ?? [])
            .Where(entry => string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
            .Select(entry => ProjectTime.TaskIdOf(entry.SourceRef))
            .Where(taskId => taskId is not null)
            .Distinct(StringComparer.Ordinal)];
}

/// <summary>
/// With Time Approval on, project managers approve the time logged on their projects, and approved time checks the
/// projects' budget thresholds.
/// </summary>
[RequireFeatures(TimeTrackerConstants.Features.Approvals)]
public sealed class TimeApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalApproverSource, ProjectManagerApproverSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalObserver, ProjectBudgetTimeApprovalObserver>());
    }
}
