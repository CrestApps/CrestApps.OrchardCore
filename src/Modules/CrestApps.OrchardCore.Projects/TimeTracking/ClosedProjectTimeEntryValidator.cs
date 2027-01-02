using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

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
