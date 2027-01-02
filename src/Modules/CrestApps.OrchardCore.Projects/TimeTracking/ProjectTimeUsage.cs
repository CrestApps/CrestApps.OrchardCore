using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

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
