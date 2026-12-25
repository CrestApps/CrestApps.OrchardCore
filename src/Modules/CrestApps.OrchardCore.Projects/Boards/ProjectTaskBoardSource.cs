using System.Security.Claims;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Boards;

/// <summary>
/// The tasks of projects on Boards (a Kanban of task statuses, plan M11 H): a board shows the tasks of the projects
/// its viewer may see, in swimlanes by project when asked, and moving a card moves the task through the task service,
/// which keeps the task's rules. The assignee moves their own task; others need the right to change its project.
/// </summary>
internal sealed class ProjectTaskBoardSource : IBoardSource
{
    private const string ProjectLane = "project";

    private readonly IProjectAccessService _access;
    private readonly IProjectTaskService _tasks;
    private readonly ProjectTaskStore _taskStore;
    private readonly ProjectStore _projects;

    internal readonly IStringLocalizer S;

    public ProjectTaskBoardSource(
        IProjectAccessService access,
        IProjectTaskService tasks,
        ProjectTaskStore taskStore,
        ProjectStore projects,
        IStringLocalizer<ProjectTaskBoardSource> stringLocalizer)
    {
        _access = access;
        _tasks = tasks;
        _taskStore = taskStore;
        _projects = projects;
        S = stringLocalizer;
    }

    public string Kind => ProjectsConstants.BoardSource;

    public LocalizedString DisplayName => S["Project tasks"];

    public LocalizedString BoardsTitle => S["Task boards"];

    public LocalizedString MenuName => S["Projects"];

    public bool FiltersByAssignee => true;

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(user, cancellationToken) is not null;

    public Task<IReadOnlyList<BoardStatus>> GetStatusesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BoardStatus>>(
        [
            new BoardStatus { Id = nameof(ProjectTaskStatus.NotStarted), Name = S["Not started"], Group = nameof(ProjectTaskStatus.NotStarted), Color = "#868e96" },
            new BoardStatus { Id = nameof(ProjectTaskStatus.InProgress), Name = S["In progress"], Group = nameof(ProjectTaskStatus.InProgress), Color = "#1971c2" },
            new BoardStatus { Id = nameof(ProjectTaskStatus.Blocked), Name = S["Blocked"], Group = nameof(ProjectTaskStatus.Blocked), Color = "#e8590c" },
            new BoardStatus { Id = nameof(ProjectTaskStatus.Completed), Name = S["Completed"], Group = nameof(ProjectTaskStatus.Completed), Color = "#2b8a3e", IsFinal = true },
            new BoardStatus { Id = nameof(ProjectTaskStatus.Cancelled), Name = S["Cancelled"], Group = nameof(ProjectTaskStatus.Cancelled), Color = "#adb5bd", IsFinal = true },
        ]);

    public Task<IReadOnlyList<BoardColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BoardColumn>>(
        [
            Column(ProjectTaskStatus.NotStarted, S["To do"]),
            Column(ProjectTaskStatus.InProgress, S["In progress"]),
            Column(ProjectTaskStatus.Blocked, S["Blocked"]),
            Column(ProjectTaskStatus.Completed, S["Done"]),
        ]);

    public Task<IReadOnlyList<BoardSwimlaneField>> GetSwimlaneFieldsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BoardSwimlaneField>>([new BoardSwimlaneField(ProjectLane, S["Project"])]);

    public async Task<BoardCardPage> GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await _access.GetScopeAsync(viewer, cancellationToken) is not { } scope)
        {
            return new BoardCardPage();
        }

        var assignee = query.Filter?.Assignee switch
        {
            BoardsConstants.Assignees.Me => scope.UserId ?? "\u0000",
            BoardsConstants.Assignees.Unassigned => string.Empty,
            _ => null,
        };
        var search = query.Filter?.Search?.Trim();
        var take = Math.Clamp(query.Take, 1, 200);
        var (tasks, total) = await _taskStore.ListAsync(scope.All ? null : scope.ProjectIds, query.StatusIds, assignee, 0, string.IsNullOrEmpty(search) ? take : 1000, cancellationToken);

        if (!string.IsNullOrEmpty(search))
        {
            tasks = [.. tasks.Where(task => (task.Title?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) || (task.Number?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))];
            total = tasks.Count;
            tasks = [.. tasks.Take(take)];
        }

        var projects = (await _projects.GetAsync(tasks.Select(task => task.ProjectId).Distinct(StringComparer.Ordinal), cancellationToken))
            .ToDictionary(project => project.ItemId, StringComparer.Ordinal);
        var cards = new List<BoardCard>();

        foreach (var task in tasks)
        {
            projects.TryGetValue(task.ProjectId, out var project);
            cards.Add(Card(task, project, await CanMoveAsync(viewer, task, project, cancellationToken), query.Board?.SwimlaneField == ProjectLane));
        }

        return new BoardCardPage { Cards = cards, Total = total };
    }

    public async Task<BoardCardState> GetCardStateAsync(string cardId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (await _taskStore.FindByIdAsync(cardId, cancellationToken) is not { } task
            || await _projects.FindByIdAsync(task.ProjectId, cancellationToken) is not { } project
            || !await _access.CanViewAsync(viewer, project, cancellationToken))
        {
            return null;
        }

        return new BoardCardState
        {
            Id = task.ItemId,
            Name = task.Title,
            StatusId = task.Status.ToString(),
            CanEdit = await CanMoveAsync(viewer, task, project, cancellationToken),
        };
    }

    public async Task<BoardSourceMoveResult> MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(move);

        if (await _taskStore.FindByIdAsync(move.CardId, cancellationToken) is not { } task
            || await _projects.FindByIdAsync(task.ProjectId, cancellationToken) is not { } project
            || !await CanMoveAsync(viewer, task, project, cancellationToken))
        {
            return new BoardSourceMoveResult { Errors = [S["You may not move this task."]] };
        }

        if (!Enum.TryParse<ProjectTaskStatus>(move.StatusId, out var status))
        {
            return new BoardSourceMoveResult { Errors = [S["The status is not one of a task's."]] };
        }

        var result = await _tasks.SetStatusAsync(task.ItemId, status, viewer?.Identity?.Name, cancellationToken);

        return result.Succeeded
            ? new BoardSourceMoveResult { Card = Card(result.Value, project, canMove: true, lanes: move.Board?.SwimlaneField == ProjectLane) }
            : new BoardSourceMoveResult { Errors = result.Errors };
    }

    private async Task<bool> CanMoveAsync(ClaimsPrincipal viewer, ProjectTask task, Project project, CancellationToken cancellationToken)
    {
        if (project is null || !ProjectsLifecycle(project))
        {
            return false;
        }

        var userId = viewer?.FindFirstValue(ClaimTypes.NameIdentifier);

        return !string.IsNullOrEmpty(userId) && string.Equals(task.AssigneeUserId, userId, StringComparison.Ordinal)
            ? await _access.CanViewAsync(viewer, project, cancellationToken)
            : await _access.CanEditAsync(viewer, project, cancellationToken);
    }

    private static bool ProjectsLifecycle(Project project)
        => ProjectLifecycle.IsOpen(project.Status);

    private BoardCard Card(ProjectTask task, Project project, bool canMove, bool lanes)
    {
        var tags = new List<BoardCardTag>();

        if (project is not null)
        {
            tags.Add(new BoardCardTag(project.Number, "fa-solid fa-diagram-project", project.Name));
        }

        if (task.IsMilestone)
        {
            tags.Add(new BoardCardTag(S["Milestone"], "fa-solid fa-diamond", Variant: "warning"));
        }

        if (task.Critical && task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled))
        {
            tags.Add(new BoardCardTag(S["Critical"], "fa-solid fa-triangle-exclamation", Variant: "danger"));
        }

        return new BoardCard
        {
            Id = task.ItemId,
            Number = task.Number,
            Title = task.Title,
            Url = $"~/Admin/projects/tasks/{task.ItemId}/edit",
            StatusId = task.Status.ToString(),
            StatusName = task.Status.ToString(),
            Group = task.Status.ToString(),
            CanMove = canMove,
            UpdatedUtc = task.ModifiedUtc ?? task.CreatedUtc,
            Tags = tags,
            Lane = lanes && project is not null ? new BoardLane(project.ItemId, $"{project.Number} {project.Name}") : null,
        };
    }

    private static BoardColumn Column(ProjectTaskStatus status, string name)
        => new()
        {
            Id = status.ToString(),
            Name = name,
            StatusIds = [status.ToString()],
            DefaultStatusId = status.ToString(),
        };
}

/// <summary>
/// With Boards on, project tasks can be shown and moved on boards.
/// </summary>
[RequireFeatures(BoardsConstants.Features.Boards)]
public sealed class BoardsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddBoardSource<ProjectTaskBoardSource>(ProjectsConstants.BoardSource);
    }
}
