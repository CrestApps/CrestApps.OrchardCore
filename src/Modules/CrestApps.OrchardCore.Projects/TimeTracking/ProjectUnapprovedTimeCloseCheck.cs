using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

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
