using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// The commands of a project: create, change status, capture a baseline, close. Each runs under the project's lock.
/// </summary>
public interface IProjectService
{
    /// <summary>
    /// Finds a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    Task<Project> FindAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the projects a scope lets a user see, newest first.
    /// </summary>
    /// <param name="scope">The scope, from <see cref="IProjectAccessService.GetScopeAsync"/>.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects and how many match.</returns>
    Task<(IReadOnlyList<Project> Projects, int Count)> ListAsync(ProjectScope scope, ProjectListQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a project: gives it its number and checks its rules.
    /// </summary>
    /// <param name="project">The new project, from <c>NewAsync</c> of its manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CreateAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a project's own values (name, dates, team, health...) under its lock, on a copy read fresh from the
    /// database, and saves it only when its rules pass. The status keeps its value: it changes through
    /// <see cref="ChangeStatusAsync"/> and <see cref="CloseAsync"/>.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="change">The change, made on the fresh copy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a project's own values and moves it to a status, saved together: a refused value or a refused move saves
    /// nothing. The move takes the rules of <see cref="ChangeStatusAsync"/> and <see cref="CloseAsync"/>, checked on the
    /// changed values.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="change">The change, made on the fresh copy.</param>
    /// <param name="status">The new status, or <see langword="null"/> to keep it.</param>
    /// <param name="closeOverrideReason">Why the project closes despite its blockers, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, ProjectStatus? status, string closeOverrideReason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a project to a status its life cycle allows. Closing goes through <see cref="CloseAsync"/>.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="status">The new status.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> ChangeStatusAsync(string projectId, ProjectStatus status, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists what keeps a project from closing: open tasks and what the close checks find.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The blockers, empty when it can close.</returns>
    Task<IReadOnlyList<ProjectCloseBlocker>> GetCloseBlockersAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes a completed project. Blockers refuse it unless a reason overrides them; the reason is kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="overrideReason">Why the project closes despite its blockers, or <see langword="null"/>.</param>
    /// <param name="actor">Who closes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CloseAsync(string projectId, string overrideReason, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures a baseline of a project's schedule, effort and budget; at most
    /// <see cref="ProjectsConstants.MaxBaselines"/> are kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="name">The baseline's name, or <see langword="null"/> to number it.</param>
    /// <param name="actor">Who captures it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CaptureBaselineAsync(string projectId, string name, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a project still in planning, or cancelled, with its tasks and change orders, under the project's lock. A
    /// project whose tasks have costs, such as approved time, or that is in use itself or by a task
    /// (<see cref="IProjectUsage"/>), such as by time logged on it, is kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> DeleteAsync(string projectId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The commands of a project task. A task of a closed or cancelled project can't be added or changed.
/// </summary>
public interface IProjectTaskService
{
    /// <summary>
    /// Finds a task.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or <see langword="null"/>.</returns>
    Task<ProjectTask> FindAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the tasks of a project, in their order.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tasks.</returns>
    Task<IReadOnlyList<ProjectTask>> ListAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a task to a project: numbers it and checks it.
    /// </summary>
    /// <param name="task">The new task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> CreateAsync(ProjectTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a changed task after checking it.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> UpdateAsync(ProjectTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a task to a status.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="status">The new status.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> SetStatusAsync(string taskId, ProjectTaskStatus status, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a milestone achieved: it is completed, and its observers are told (once).
    /// </summary>
    /// <param name="taskId">The milestone.</param>
    /// <param name="actor">Who achieved it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The milestone, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> AchieveMilestoneAsync(string taskId, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a task, and the dependencies on it. A task with costs, or in use (<see cref="IProjectUsage"/>), such as by
    /// time logged on it, is kept: it is cancelled instead.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> DeleteAsync(string taskId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Works out a project's schedule from its tasks and saves the tasks whose dates changed, under the project's lock.
/// </summary>
public interface IProjectScheduleService
{
    /// <summary>
    /// Recalculates a project's schedule: dates, slack, critical path and phase rollups. A cycle is refused and nothing
    /// changes.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What changed, or why nothing could.</returns>
    Task<ProjectScheduleOutcome> RecalculateAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds the network of a project and its tasks, as the scheduler reads it.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tasks">Its tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The network.</returns>
    Task<ScheduleNetwork> BuildNetworkAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default);
}

/// <summary>
/// Works out the schedule of a network of tasks: forward and backward passes over the working minutes of a calendar,
/// for finish-to-start, start-to-start, finish-to-finish and start-to-finish links with lags, pins that are kept and
/// flagged, total slack and the critical path, and phase rollups. It is pure: it reads nothing and saves nothing.
/// </summary>
public interface IProjectScheduler
{
    /// <summary>
    /// Schedules a network.
    /// </summary>
    /// <param name="network">The network.</param>
    /// <returns>The schedule, or why the network was refused.</returns>
    ScheduleResult Schedule(ScheduleNetwork network);
}

/// <summary>
/// Says which projects a user may see and change (plan M11 I): every project with <c>ViewAllProjects</c>, else the
/// projects the user manages or is on the team of with <c>ViewOwnProjects</c>. Every list, data set, board, record
/// source, timeline and attachment check goes through it.
/// </summary>
public interface IProjectAccessService
{
    /// <summary>
    /// Gets the projects a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see no project.</returns>
    Task<ProjectScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may see a project.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may change a project and its tasks: they may see it and manage projects, or they manage it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanEditAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may see a project's money: budget amounts, costs and actuals.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewFinancialsAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads a project's budget against its actuals from every cost source, and tells observers when a threshold is
/// reached.
/// </summary>
public interface IProjectBudgetService
{
    /// <summary>
    /// Gets a project's budget, actuals and forecast.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The summary.</returns>
    Task<ProjectBudgetSummary> GetSummaryAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the observers of each budget threshold the project's actuals reached since the last check, once each.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thresholds newly reached, in percent.</returns>
    Task<IReadOnlyList<int>> CheckThresholdsAsync(string projectId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Makes projects from templates.
/// </summary>
public interface IProjectTemplateService
{
    /// <summary>
    /// Creates a project from a template: its phases, tasks with their work roles, dependencies and budget, then works
    /// out its schedule. The project's own values (name, account, start) come from <paramref name="project"/>.
    /// </summary>
    /// <param name="templateId">The template.</param>
    /// <param name="project">The new project, with its name, account, start and manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CreateProjectAsync(string templateId, Project project, CancellationToken cancellationToken = default);
}

/// <summary>
/// The life cycle of change orders: submitted to Approvals, approved or rejected, and applied to the budget once.
/// </summary>
/// <remarks>
/// Nobody decides their own figures: <see cref="ApproveAsync"/> and <see cref="RejectAsync"/> refuse the person who wrote
/// the change order, who last changed its effort or amount, or who submitted it. The rule lives here, so every caller (a
/// page, the customer's portal, Approvals, an API) is held to it, provided it passes the id of the person who decides. The
/// service doesn't check permissions: a caller checks first that the person may decide change orders of the project.
/// </remarks>
public interface IChangeOrderService
{
    /// <summary>
    /// Creates a change order of a project.
    /// </summary>
    /// <param name="changeOrder">The new change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> CreateAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a draft change order for approval. It is refused, and stays a draft, while an
    /// <see cref="IChangeOrderSubmitCheck"/> holds it, such as when its approval policy leaves nobody to decide it.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="requester">Who submits it, who then never decides it, or <see langword="null"/> when a workflow does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> SubmitAsync(string changeOrderId, ClaimsPrincipal requester, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds why a submitted change order can't be decided by a person now: something else decides it first, such as a
    /// pending approval request, or the person wrote it, last changed its figures or submitted it. A page asks before it
    /// offers the decision; <see cref="ApproveAsync"/> and <see cref="RejectAsync"/> refuse for the same reasons.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="userId">The person, or <see langword="null"/> when nobody is asking for themselves.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when nothing holds the decision.</returns>
    Task<string> GetDecisionBlockerAsync(ChangeOrder changeOrder, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a submitted change order back to a draft, such as when its approval request is withdrawn.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> WithdrawAsync(string changeOrderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a submitted change order and applies it to the project's budget. Refused while something else decides it,
    /// and to the person who wrote it, last changed its figures or submitted it.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="userId">The user id of the person who approves it. Pass <see langword="null"/> only when no person
    /// does, such as a workflow: the rule against approving one's own figures can't be checked then.</param>
    /// <param name="actor">The name kept as who approved it.</param>
    /// <param name="note">The approver's note.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> ApproveAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rejects a submitted change order. Refused as <see cref="ApproveAsync"/> is.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="userId">The user id of the person who rejects it, or <see langword="null"/> only when no person
    /// does, such as a workflow.</param>
    /// <param name="actor">The name kept as who rejected it.</param>
    /// <param name="note">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> RejectAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the change orders of a project, newest first.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    Task<IReadOnlyList<ChangeOrder>> ListAsync(string projectId, CancellationToken cancellationToken = default);
}
