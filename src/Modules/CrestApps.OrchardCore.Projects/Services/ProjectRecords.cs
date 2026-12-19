using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Finds and describes projects for links and pickers, within the searching user's project scope.
/// </summary>
internal sealed class ProjectRecordSource : IRecordSource
{
    private readonly IProjectAccessService _access;
    private readonly IProjectService _projects;
    private readonly ProjectStore _store;
    private readonly IStringLocalizer S;

    public ProjectRecordSource(IProjectAccessService access, IProjectService projects, ProjectStore store, IStringLocalizer<ProjectStatusNames> stringLocalizer)
    {
        _access = access;
        _projects = projects;
        _store = store;
        S = stringLocalizer;
    }

    public string Kind => ProjectsConstants.RecordKinds.Project;

    [JsonIgnore]
    public LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProjectRecordSource>("Project");

    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(user, cancellationToken) is not null;

    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        if (await _access.GetScopeAsync(search?.User, cancellationToken) is not { } scope)
        {
            return [];
        }

        var (projects, _) = await _projects.ListAsync(scope, new ProjectListQuery { Search = search.Text, Take = Math.Clamp(search.Count, 1, 50) }, cancellationToken);

        return [.. projects.Select(Summary)];
    }

    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => (await _store.GetAsync(ids ?? [], cancellationToken)).ToDictionary(project => project.ItemId, Summary, StringComparer.Ordinal);

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(id) && await _store.FindByIdAsync(id, cancellationToken) is { } project && await _access.CanViewAsync(user, project, cancellationToken);

    private RecordSummary Summary(Project project)
        => new()
        {
            Id = project.ItemId,
            Title = $"{project.Number} {project.Name}".Trim(),
            Description = ProjectStatusNames.Of(S, project.Status),
            AdminUrl = $"~/Admin/projects/detail/{project.ItemId}",
        };
}

/// <summary>
/// Finds and describes project tasks for links (such as a task linked to a ticket), within the user's project scope.
/// </summary>
internal sealed class ProjectTaskRecordSource : IRecordSource
{
    private readonly IProjectAccessService _access;
    private readonly ProjectStore _projects;
    private readonly ProjectTaskStore _tasks;
    private readonly IStringLocalizer S;

    public ProjectTaskRecordSource(IProjectAccessService access, ProjectStore projects, ProjectTaskStore tasks, IStringLocalizer<ProjectStatusNames> stringLocalizer)
    {
        _access = access;
        _projects = projects;
        _tasks = tasks;
        S = stringLocalizer;
    }

    public string Kind => ProjectsConstants.RecordKinds.ProjectTask;

    [JsonIgnore]
    public LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProjectTaskRecordSource>("Project task");

    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(user, cancellationToken) is not null;

    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        if (await _access.GetScopeAsync(search?.User, cancellationToken) is not { } scope)
        {
            return [];
        }

        var statuses = Enum.GetNames<ProjectTaskStatus>();
        var (tasks, _) = await _tasks.ListAsync(scope.All ? null : scope.ProjectIds, statuses, null, 0, 200, cancellationToken);
        var text = search.Text?.Trim();

        return [.. tasks
            .Where(task => string.IsNullOrEmpty(text) || (task.Title?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false) || (task.Number?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
            .Take(Math.Clamp(search.Count, 1, 50))
            .Select(Summary)];
    }

    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => (await _tasks.GetAsync(ids ?? [], cancellationToken)).ToDictionary(task => task.ItemId, Summary, StringComparer.Ordinal);

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(id)
            && await _tasks.FindByIdAsync(id, cancellationToken) is { } task
            && await _projects.FindByIdAsync(task.ProjectId, cancellationToken) is { } project
            && await _access.CanViewAsync(user, project, cancellationToken);

    private RecordSummary Summary(ProjectTask task)
        => new()
        {
            Id = task.ItemId,
            Title = $"{task.Number} {task.Title}".Trim(),
            Description = ProjectStatusNames.Of(S, task.Status),
            AdminUrl = $"~/Admin/projects/tasks/{task.ItemId}/edit",
        };
}

/// <summary>
/// Says who may read and write a project's timeline: everyone who may see the project reads it and adds notes.
/// </summary>
internal sealed class ProjectTimelineAccess : ITimelineAccessProvider
{
    private readonly IProjectAccessService _access;
    private readonly ProjectStore _projects;

    public ProjectTimelineAccess(IProjectAccessService access, ProjectStore projects)
    {
        _access = access;
        _projects = projects;
    }

    public string SubjectKind => ProjectsConstants.RecordKinds.Project;

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => await ProjectAsync(subject, cancellationToken) is { } project && await _access.CanViewAsync(user, project, cancellationToken);

    public async Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => visibility == TimelineVisibility.Internal
            && (string.Equals(kind, TimelineConstants.Kinds.Note, StringComparison.Ordinal) || string.Equals(kind, TimelineConstants.Kinds.Comment, StringComparison.Ordinal))
            && await ProjectAsync(subject, cancellationToken) is { } project
            && await _access.CanViewAsync(user, project, cancellationToken);

    private async Task<Project> ProjectAsync(RecordRef subject, CancellationToken cancellationToken)
        => subject.IsEmpty || !string.Equals(subject.Kind, SubjectKind, StringComparison.Ordinal) ? null : await _projects.FindByIdAsync(subject.Id, cancellationToken);
}

/// <summary>
/// Says who may read and attach a project's files: who may see the project reads them, who may change it attaches.
/// </summary>
internal sealed class ProjectAttachmentAccess : IAttachmentAccessProvider
{
    private readonly IProjectAccessService _access;
    private readonly ProjectStore _projects;

    public ProjectAttachmentAccess(IProjectAccessService access, ProjectStore projects)
    {
        _access = access;
        _projects = projects;
    }

    public string OwnerKind => ProjectsConstants.RecordKinds.Project;

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => await ProjectAsync(owner, cancellationToken) is { } project && await _access.CanViewAsync(user, project, cancellationToken);

    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => await ProjectAsync(owner, cancellationToken) is { } project && await _access.CanEditAsync(user, project, cancellationToken);

    private async Task<Project> ProjectAsync(RecordRef owner, CancellationToken cancellationToken)
        => owner.IsEmpty || !string.Equals(owner.Kind, OwnerKind, StringComparison.Ordinal) ? null : await _projects.FindByIdAsync(owner.Id, cancellationToken);
}

/// <summary>
/// Lets rate cards be scoped to a project: work on the project is priced by its card first.
/// </summary>
internal sealed class ProjectRateScopeProvider : IRateScopeProvider
{
    private readonly ProjectStore _projects;

    public ProjectRateScopeProvider(ProjectStore projects)
    {
        _projects = projects;
    }

    public string ScopeKind => RatesConstants.ScopeKinds.Project;

    public async Task<IReadOnlyList<RateScopeChoice>> SearchAsync(string text, int count, CancellationToken cancellationToken = default)
    {
        var (projects, _) = await _projects.ListAsync(new ProjectScope { All = true }, new ProjectListQuery { Search = text, Take = Math.Clamp(count, 1, 50) }, cancellationToken);

        return [.. projects.Select(project => new RateScopeChoice(new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId), $"{project.Number} {project.Name}"))];
    }

    public async Task<string> GetDisplayTextAsync(RecordRef scope, CancellationToken cancellationToken = default)
        => scope.IsEmpty ? null : await _projects.FindByIdAsync(scope.Id, cancellationToken) is { } project ? $"{project.Number} {project.Name}" : null;
}
