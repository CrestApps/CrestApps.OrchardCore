using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Lets a person log time on a task only as the task's <b>Log time</b> page does, and on a project itself only while it is
/// running and they manage it or are on its team.
/// </summary>
internal sealed class ProjectTimeEntryRecordAccess : ITimeEntryRecordAccess
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;
    private readonly ProjectTimeAccess _timeAccess;

    internal readonly IStringLocalizer S;

    public ProjectTimeEntryRecordAccess(
        ProjectTaskStore tasks,
        ProjectStore projects,
        ProjectTimeAccess timeAccess,
        IStringLocalizer<ProjectTimeEntryRecordAccess> stringLocalizer)
    {
        _tasks = tasks;
        _projects = projects;
        _timeAccess = timeAccess;
        S = stringLocalizer;
    }

    public async Task<string> FindRefusalAsync(ClaimsPrincipal user, RecordRef record, CancellationToken cancellationToken = default)
    {
        if (string.Equals(record.Kind, ProjectsConstants.RecordKinds.ProjectTask, StringComparison.Ordinal))
        {
            var task = await _tasks.FindByIdAsync(record.Id, cancellationToken);
            var project = task is null ? null : await _projects.FindByIdAsync(task.ProjectId, cancellationToken);

            return await _timeAccess.CanLogAsync(user, project, task, cancellationToken)
                ? null
                : S["You can't log time on this project task."];
        }

        if (string.Equals(record.Kind, ProjectsConstants.RecordKinds.Project, StringComparison.Ordinal))
        {
            var project = await _projects.FindByIdAsync(record.Id, cancellationToken);

            return await _timeAccess.CanLogAsync(user, project, cancellationToken)
                ? null
                : S["You can't log time on this project."];
        }

        return null;
    }
}

/// <summary>
/// Gives time logged on a task that names no work role the task's own, as the task's <b>Log time</b> page does, so time
/// from any source (the API, an accepted suggestion) is rated the same way.
/// </summary>
internal sealed class ProjectTaskTimeEntryDefaults : ITimeEntryDefaultsProvider
{
    private readonly ProjectTaskStore _tasks;

    public ProjectTaskTimeEntryDefaults(ProjectTaskStore tasks)
    {
        _tasks = tasks;
    }

    public int Order => TimeEntryDefaultsOrder.Subject;

    public async Task<TimeEntryDefaults> GetDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.IsNullOrEmpty(entry.WorkRoleId)
            || !string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal)
            || ProjectTime.TaskIdOf(entry.SourceRef) is not { } taskId
            || await _tasks.FindByIdAsync(taskId, cancellationToken) is not { WorkRoleId.Length: > 0 } task)
        {
            return null;
        }

        return new TimeEntryDefaults { WorkRoleId = task.WorkRoleId };
    }
}
