using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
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

        var projectIds = await ProjectTimeEntries.ProjectIdsOfAsync(entries, _tasks, cancellationToken);

        if (projectIds.Count == 0)
        {
            return [];
        }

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

/// <summary>
/// Reads the projects of time entries.
/// </summary>
internal static class ProjectTimeEntries
{
    /// <summary>
    /// Lists the projects entries were logged on, themselves or a task of theirs.
    /// </summary>
    public static async Task<List<string>> ProjectIdsOfAsync(IEnumerable<TimeEntry> entries, ProjectTaskStore tasks, CancellationToken cancellationToken)
    {
        var refs = (entries ?? [])
            .Where(entry => string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
            .Select(entry => entry.SourceRef)
            .ToList();
        var taskIds = refs.Select(ProjectTime.TaskIdOf).Where(taskId => taskId is not null).Distinct(StringComparer.Ordinal).ToList();
        var ofTasks = taskIds.Count == 0 ? [] : (await tasks.GetAsync(taskIds, cancellationToken)).Select(task => task.ProjectId);

        return [.. refs.Select(ProjectTime.ProjectIdOf).Concat(ofTasks).Where(projectId => !string.IsNullOrEmpty(projectId)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds the project an entry was logged on, itself or a task of its, or <see langword="null"/> when it wasn't logged
    /// on one.
    /// </summary>
    public static async Task<Project> FindProjectAsync(TimeEntry entry, ProjectTaskStore tasks, ProjectStore projects, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
        {
            return null;
        }

        var projectId = ProjectTime.ProjectIdOf(entry.SourceRef)
            ?? (ProjectTime.TaskIdOf(entry.SourceRef) is { } taskId ? (await tasks.FindByIdAsync(taskId, cancellationToken))?.ProjectId : null);

        return string.IsNullOrEmpty(projectId) ? null : await projects.FindByIdAsync(projectId, cancellationToken);
    }
}

/// <summary>
/// Keeps a project with time not approved yet from closing (plan M11 D rule 6): time logged on its tasks that is open or
/// submitted, or still running.
/// </summary>
internal sealed class ProjectUnapprovedTimeCloseCheck : IProjectCloseCheck
{
    private readonly ITimeTrackerService _time;
    private readonly IServiceProvider _services;

    internal readonly Microsoft.Extensions.Localization.IStringLocalizer S;

    public ProjectUnapprovedTimeCloseCheck(ITimeTrackerService time, IServiceProvider services, Microsoft.Extensions.Localization.IStringLocalizer<ProjectUnapprovedTimeCloseCheck> stringLocalizer)
    {
        _time = time;
        _services = services;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<ProjectCloseBlocker>> GetBlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        var entries = await _time.ListAsync(new TimeEntryQuery
        {
            Source = ProjectsConstants.TimeSource,
            SourceRefs = [ProjectTime.SourceRefOfProject(project.ItemId), .. (tasks ?? []).Select(task => ProjectTime.SourceRefOf(task.ItemId))],
        }, cancellationToken);

        // Without Time Approval, nothing is ever approved, so only running time keeps a project open.
        var approving = _services.GetService<ITimeApprovalService>() is not null;
        var unapproved = entries.Count(entry => entry.EndUtc is null || (approving && entry.ApprovalState is TimeEntryApprovalState.Open or TimeEntryApprovalState.Submitted));

        return unapproved == 0
            ? []
            : [new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.UnapprovedTime, S["{0} time entries on the project's tasks are not approved yet.", unapproved], unapproved)];
    }
}

/// <summary>
/// Keeps a project or a task with time logged on it, approved or not yet, from being deleted: the time would have no
/// project to be billed as, and would hold its whole period back when it is posted.
/// </summary>
internal sealed class ProjectTimeUsage : IProjectUsage
{
    private readonly ITimeTrackerService _time;

    internal readonly IStringLocalizer S;

    public ProjectTimeUsage(ITimeTrackerService time, IStringLocalizer<ProjectTimeUsage> stringLocalizer)
    {
        _time = time;
        S = stringLocalizer;
    }

    // The kinds of record are those the source refs of project time name.
    public async Task<string> GetUsageAsync(RecordRef record, CancellationToken cancellationToken = default)
        => (await _time.ListAsync(new TimeEntryQuery { Source = ProjectsConstants.TimeSource, SourceRef = record.ToString() }, cancellationToken)).Count > 0
            ? S["Time is logged on it."]
            : null;
}

/// <summary>
/// Refuses time on the tasks of a closed or cancelled project wherever it is entered (the task's Log Time page, My Week,
/// the timesheet, the API or a timer), as the Log Time page does.
/// </summary>
internal sealed class ClosedProjectTimeEntryValidator : ITimeEntryValidator
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;

    internal readonly IStringLocalizer S;

    public ClosedProjectTimeEntryValidator(ProjectTaskStore tasks, ProjectStore projects, IStringLocalizer<ClosedProjectTimeEntryValidator> stringLocalizer)
    {
        _tasks = tasks;
        _projects = projects;
        S = stringLocalizer;
    }

    public async Task<string> ValidateAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        if (await ProjectTimeEntries.FindProjectAsync(entry, _tasks, _projects, cancellationToken) is not { } project
            || project.Status is not (ProjectStatus.Closed or ProjectStatus.Cancelled))
        {
            return null;
        }

        return project.Status == ProjectStatus.Closed
            ? S["The project {0} is closed, so no time can be logged on its tasks.", project.Name]
            : S["The project {0} is cancelled, so no time can be logged on its tasks.", project.Name];
    }
}

/// <summary>
/// With Time Tracker on, time not approved yet keeps a project from closing, a project or a task with time logged on it
/// isn't deleted, no time is logged on the tasks of a closed or cancelled project, and time on a project's tasks is billed
/// as the project is, to its account.
/// </summary>
[RequireFeatures(TimeTrackerConstants.Features.TimeTracker)]
public sealed class TimeTrackerStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectCloseCheck<ProjectUnapprovedTimeCloseCheck>();
        services.AddProjectUsage<ProjectTimeUsage>();
        services.AddTimeEntryValidator<ClosedProjectTimeEntryValidator>();
        services.AddTimeEntryBillingRule<ProjectTimeBillingRule>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryPartyResolver, ProjectTimeEntryPartyResolver>());
        services.AddTimeEntryRecordSource(ProjectsConstants.RecordKinds.ProjectTask, ProjectsConstants.TimeSource);
        services.AddTimeEntryRecordSource(ProjectsConstants.RecordKinds.Project, ProjectsConstants.TimeSource);
        services.AddTimeEntryRecordAccess<ProjectTimeEntryRecordAccess>();
        services.AddTimeEntryDefaultsProvider<ProjectTaskTimeEntryDefaults>();
    }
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
