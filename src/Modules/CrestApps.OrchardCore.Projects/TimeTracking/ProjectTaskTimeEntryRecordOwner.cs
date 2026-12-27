using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Saves time that something else logs on a project task, such as an accepted time suggestion, as the task's own time,
/// with the task's work role as the task's Log time page does.
/// </summary>
internal sealed class ProjectTaskTimeEntryRecordOwner : ITimeEntryRecordOwner
{
    private readonly ProjectTaskStore _tasks;

    public ProjectTaskTimeEntryRecordOwner(ProjectTaskStore tasks)
    {
        _tasks = tasks;
    }

    public string RecordKind => ProjectsConstants.RecordKinds.ProjectTask;

    public async Task FillAsync(TimeEntry entry, string recordId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        entry.Source = ProjectsConstants.TimeSource;
        entry.SourceRef = ProjectTime.SourceRefOf(recordId);

        if (string.IsNullOrEmpty(entry.WorkRoleId))
        {
            entry.WorkRoleId = (await _tasks.FindByIdAsync(recordId, cancellationToken))?.WorkRoleId;
        }
    }
}
