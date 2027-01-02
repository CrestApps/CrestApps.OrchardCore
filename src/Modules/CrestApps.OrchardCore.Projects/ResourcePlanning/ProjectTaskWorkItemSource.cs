using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.ResourcePlanning;

/// <summary>
/// The tasks of projects as resource planning's demand (plan M12 J): the scheduled tasks assigned to people, and the
/// role demands, the tasks nobody is assigned to yet that need a work role. A task's effort is what is left of it,
/// spread over its scheduled dates. The viewer sees the tasks of the projects they may see (<see cref="IProjectAccessService"/>);
/// the others are busy time. Filling a role demand assigns the task through the task service.
/// </summary>
internal sealed class ProjectTaskWorkItemSource : IWorkItemSource
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    private static readonly string[] _openStatuses =
    [
        nameof(ProjectTaskStatus.NotStarted),
        nameof(ProjectTaskStatus.InProgress),
        nameof(ProjectTaskStatus.Blocked),
    ];

    private readonly ISession _session;
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;
    private readonly IProjectAccessService _access;
    private readonly IProjectTaskService _taskService;

    internal readonly IStringLocalizer S;

    public ProjectTaskWorkItemSource(
        ISession session,
        ProjectTaskStore tasks,
        ProjectStore projects,
        IProjectAccessService access,
        IProjectTaskService taskService,
        IStringLocalizer<ProjectTaskWorkItemSource> stringLocalizer)
    {
        _session = session;
        _tasks = tasks;
        _projects = projects;
        _access = access;
        _taskService = taskService;
        S = stringLocalizer;
    }

    public string Kind => ProjectsConstants.RecordKinds.ProjectTask;

    public LocalizedString DisplayName => S["Project tasks"];

    public string ParentKind => ProjectsConstants.RecordKinds.Project;

    public LocalizedString ParentDisplayName => S["Project"];

    public async Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var userIds = query.People.Select(person => person.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (userIds.Length == 0 && !query.IncludeRoleDemands)
        {
            return [];
        }

        var projectIds = await NarrowProjectsAsync(query, cancellationToken);

        if (projectIds is { Length: 0 })
        {
            return [];
        }

        var from = query.FromUtc;
        var to = query.ToUtc;
        var rows = _session.QueryIndex<ProjectTaskIndex>(index => index.StartUtc < to && index.FinishUtc > from && !index.IsMilestone, collection: ProjectsConstants.CollectionName);

        if (!query.IncludeClosed)
        {
            rows = rows.Where(index => index.Status.IsIn(_openStatuses));
        }

        if (projectIds is not null)
        {
            rows = rows.Where(index => index.ProjectId.IsIn(projectIds));
        }

        var assigned = userIds.Length > 0 ? userIds : _none;
        var roles = query.WorkRoleIds.Count > 0 ? query.WorkRoleIds.ToArray() : null;

        rows = !query.IncludeRoleDemands
            ? rows.Where(index => index.AssigneeUserId.IsIn(assigned))
            : roles is null
                ? rows.Where(index => index.AssigneeUserId.IsIn(assigned) || (index.AssigneeUserId == null && index.WorkRoleId != null))
                : rows.Where(index => index.AssigneeUserId.IsIn(assigned) || (index.AssigneeUserId == null && index.WorkRoleId.IsIn(roles)));

        var ids = (await rows.OrderBy(index => index.StartUtc).ThenBy(index => index.Id).Take(ResourcePlanningConstants.MaxWorkItems).ListAsync(cancellationToken))
            .Select(row => row.ItemId)
            .ToList();

        return await SummariesAsync(ids, query.People, viewer, query.IncludeClosed, cancellationToken);
    }

    public Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
        => SummariesAsync([.. (ids ?? []).Take(ResourcePlanningConstants.MaxWorkItems)], [], viewer, includeClosed: true, cancellationToken);

    public async Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
    {
        if (await _access.GetScopeAsync(viewer, cancellationToken) is not { } scope)
        {
            return [];
        }

        var rows = _session.QueryIndex<ProjectTaskIndex>(index => index.Status.IsIn(_openStatuses) && !index.IsMilestone, collection: ProjectsConstants.CollectionName);

        if (!scope.All)
        {
            var projectIds = scope.ProjectIds is { Count: > 0 } ? scope.ProjectIds.ToArray() : _none;

            rows = rows.Where(index => index.ProjectId.IsIn(projectIds));
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var search = text.Trim();

            rows = rows.Where(index => index.Title.Contains(search) || index.Number.Contains(search));
        }

        var ids = (await rows.OrderBy(index => index.Title).ThenBy(index => index.Id).Take(Math.Clamp(take, 1, 100)).ListAsync(cancellationToken))
            .Select(row => row.ItemId)
            .ToList();

        return [.. (await SummariesAsync(ids, [], viewer, includeClosed: false, cancellationToken)).Where(item => item.CanView)];
    }

    public async Task<WorkItemAssignResult> AssignAsync(string id, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);

        if (await _tasks.FindByIdAsync(id, cancellationToken) is not { } task
            || await _projects.FindByIdAsync(task.ProjectId, cancellationToken) is not { } project
            || !await _access.CanEditAsync(actor, project, cancellationToken))
        {
            return new WorkItemAssignResult { Errors = [S["You may not assign this task."]] };
        }

        if (string.IsNullOrEmpty(person.UserId))
        {
            return new WorkItemAssignResult { Errors = [S["A task is assigned to a user; this person has no user account."]] };
        }

        if (string.Equals(task.AssigneeUserId, person.UserId, StringComparison.Ordinal))
        {
            return new WorkItemAssignResult();
        }

        task.AssigneeUserId = person.UserId;

        var result = await _taskService.UpdateAsync(task, cancellationToken);

        return result.Succeeded ? new WorkItemAssignResult() : new WorkItemAssignResult { Errors = result.Errors };
    }

    // The projects the query is narrowed to by its project or account, or null for any.
    private async Task<string[]> NarrowProjectsAsync(WorkItemQuery query, CancellationToken cancellationToken)
    {
        string[] ids = null;

        if (!query.Parent.IsEmpty)
        {
            ids = string.Equals(query.Parent.Kind, ProjectsConstants.RecordKinds.Project, StringComparison.Ordinal) ? [query.Parent.Id] : [];
        }

        if (!string.IsNullOrEmpty(query.AccountId))
        {
            var accountId = query.AccountId;
            var ofAccount = (await _session.QueryIndex<ProjectIndex>(index => index.AccountId == accountId, collection: ProjectsConstants.CollectionName).ListAsync(cancellationToken))
                .Select(row => row.ItemId);

            ids = ids is null ? [.. ofAccount] : [.. ids.Intersect(ofAccount, StringComparer.Ordinal)];
        }

        return ids;
    }

    private async Task<IReadOnlyList<WorkItemSummary>> SummariesAsync(List<string> ids, IReadOnlyList<WorkItemPerson> people, ClaimsPrincipal viewer, bool includeClosed, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var tasks = await _tasks.GetAsync(ids, cancellationToken);
        var projects = (await _projects.GetAsync(tasks.Select(task => task.ProjectId).Distinct(StringComparer.Ordinal), cancellationToken))
            .ToDictionary(project => project.ItemId, StringComparer.Ordinal);
        var scope = viewer is null ? null : await _access.GetScopeAsync(viewer, cancellationToken);
        var staffByUser = people
            .Where(person => !string.IsNullOrEmpty(person.UserId))
            .GroupBy(person => person.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().StaffMemberId, StringComparer.Ordinal);
        var summaries = new List<WorkItemSummary>();

        // The store does not keep the order asked for; keep the order of the ids (by start).
        var position = ids
            .Select((id, index) => (id, index))
            .GroupBy(entry => entry.id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().index, StringComparer.Ordinal);

        foreach (var task in tasks.Where(task => task.StartUtc.HasValue && task.FinishUtc.HasValue).OrderBy(task => position.GetValueOrDefault(task.ItemId, int.MaxValue)))
        {
            projects.TryGetValue(task.ProjectId, out var project);

            // The open tasks of a cancelled or closed project are no work anyone will do: they take nobody's capacity.
            if (!includeClosed && project?.Status is ProjectStatus.Cancelled or ProjectStatus.Closed)
            {
                continue;
            }

            var summary = new WorkItemSummary
            {
                Item = new RecordRef(Kind, task.ItemId),
                Number = task.Number,
                Title = task.Title,
                Url = $"~/Admin/projects/tasks/{task.ItemId}/edit",
                AccountId = project?.AccountId,
                Parent = project is null ? default : new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId),
                ParentTitle = project is null ? null : $"{project.Number} {project.Name}",
                Assignees = string.IsNullOrEmpty(task.AssigneeUserId) ? [] : [new WorkItemPerson(staffByUser.GetValueOrDefault(task.AssigneeUserId), task.AssigneeUserId)],
                WorkRoleId = task.WorkRoleId,
                StartUtc = task.StartUtc.Value,
                EndUtc = task.FinishUtc.Value,
                EffortMinutes = EffortOf(task, project),
                Status = StatusOf(task, project),
                CanView = scope?.Allows(task.ProjectId) ?? false,
            };

            summaries.Add(summary.CanView ? summary : summary.Mask());
        }

        return summaries;
    }

    // What is left of a task: its remaining effort once someone has started it, else its estimate; nothing once the task
    // or its project is done or cancelled.
    private static int EffortOf(ProjectTask task, Project project)
        => project?.Status is ProjectStatus.Cancelled or ProjectStatus.Closed ? 0 : Math.Max(0, task.Status switch
        {
            ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled => 0,
            ProjectTaskStatus.NotStarted => Math.Max(task.EstimateMinutes, task.RemainingMinutes),
            _ => task.RemainingMinutes,
        });

    private static WorkItemStatus StatusOf(ProjectTask task, Project project)
        => project?.Status is ProjectStatus.Cancelled
            ? WorkItemStatus.Cancelled
            : task.Status switch
            {
                ProjectTaskStatus.InProgress => WorkItemStatus.InProgress,
                ProjectTaskStatus.Completed => WorkItemStatus.Done,
                ProjectTaskStatus.Cancelled => WorkItemStatus.Cancelled,
                _ => WorkItemStatus.Planned,
            };
}

/// <summary>
/// Releases the allocations of project work that no longer needs anyone's time (plan M12 D): a task completed,
/// cancelled or deleted, and every task of a project that is cancelled or closed.
/// </summary>
internal sealed class ProjectAllocationReleaser : CatalogEntryHandlerBase<ProjectTask>, IProjectObserver
{
    // The allocation service reaches the work item sources, and the project task source reaches the project services
    // that call every project observer, this one included: resolve it when it is used, not when this is built.
    private readonly Lazy<IAllocationService> _allocations;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public ProjectAllocationReleaser(
        Lazy<IAllocationService> allocations,
        ISession session,
        IStringLocalizer<ProjectAllocationReleaser> stringLocalizer)
    {
        _allocations = allocations;
        _session = session;
        S = stringLocalizer;
    }

    private IAllocationService Allocations => _allocations.Value;

    public async Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
    {
        if (task.Status is ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled)
        {
            await Allocations.ReleaseForWorkItemAsync(new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId), task.Status == ProjectTaskStatus.Completed ? S["The task was completed."] : S["The task was cancelled."], cancellationToken);
        }
    }

    public async Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
    {
        if (project.Status == ProjectStatus.Cancelled)
        {
            await ReleaseProjectAsync(project, cancellationToken);
        }
    }

    public Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
        => ReleaseProjectAsync(project, cancellationToken);

    public override async Task DeletedAsync(DeletedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => await Allocations.ReleaseForWorkItemAsync(new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, context.Model.ItemId), S["The task was deleted."], cancellationToken);

    private async Task ReleaseProjectAsync(Project project, CancellationToken cancellationToken)
    {
        var reason = project.Status == ProjectStatus.Cancelled ? S["The project was cancelled."] : S["The project was closed."];

        var projectId = project.ItemId;
        var taskIds = (await _session.QueryIndex<ProjectTaskIndex>(index => index.ProjectId == projectId, collection: ProjectsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(row => row.ItemId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var allocations = Allocations;

        foreach (var taskId in taskIds)
        {
            await allocations.ReleaseForWorkItemAsync(new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, taskId), reason, cancellationToken);
        }
    }
}

/// <summary>
/// With Resource Planning on, project tasks and role demands are demand on the planning board.
/// </summary>
[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]
public sealed class ResourcePlanningStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkItemSource<ProjectTaskWorkItemSource>(ProjectsConstants.RecordKinds.ProjectTask);
        services.AddProjectObserver<ProjectAllocationReleaser>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectTask>, ProjectAllocationReleaser>());
    }
}
