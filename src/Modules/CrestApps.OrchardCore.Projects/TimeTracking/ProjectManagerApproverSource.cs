using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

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
