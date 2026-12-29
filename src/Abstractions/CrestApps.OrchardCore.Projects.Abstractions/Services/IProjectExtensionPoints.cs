using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Gives the actual costs of a project's work from a module that records them: Time Tracker gives approved time at
/// cost, Expenses approved expenses, Inventory parts used. The budget service adds them up. Register one with
/// <c>services.AddProjectCostSource&lt;T&gt;()</c>.
/// </summary>
public interface IProjectCostSource
{
    /// <summary>
    /// Gets the costs of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="taskIds">The ids of the project's tasks, for sources that record costs on tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The costs.</returns>
    Task<IReadOnlyList<ProjectCost>> GetCostsAsync(Project project, IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds what keeps a project from closing (plan M11 D rule 6), such as time not approved yet or billable work not
/// invoiced. Register one with <c>services.AddProjectCloseCheck&lt;T&gt;()</c>.
/// </summary>
public interface IProjectCloseCheck
{
    /// <summary>
    /// Finds the blockers of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tasks">Its tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The blockers, empty when this check finds none.</returns>
    Task<IReadOnlyList<ProjectCloseBlocker>> GetBlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default);
}

/// <summary>
/// Tells whether a module's records point to a project or to one of its tasks, such as time logged on it. One in use
/// can't be deleted: it is cancelled instead, so the records keep what they point to. Register one with
/// <c>services.AddProjectUsage&lt;T&gt;()</c>.
/// </summary>
public interface IProjectUsage
{
    /// <summary>
    /// Returns why the record is in use, such as "Time is logged on it.", or <see langword="null"/> when no record of the
    /// module points to it.
    /// </summary>
    /// <param name="record">The project or the task: its kind is <see cref="ProjectsConstants.RecordKinds.Project"/> or
    /// <see cref="ProjectsConstants.RecordKinds.ProjectTask"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    Task<string> GetUsageAsync(RecordRef record, CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds what keeps a submitted change order from being approved or rejected, whoever decides it and wherever, such as
/// an approval request that waits for its approvers. <see cref="IChangeOrderService"/> asks every check under the
/// project's lock, so the project's page, the customer's portal and a workflow are held alike. Register one with
/// <c>services.AddChangeOrderDecisionCheck&lt;T&gt;()</c>.
/// </summary>
public interface IChangeOrderDecisionCheck
{
    /// <summary>
    /// Finds why a change order can't be decided now.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when this check lets it be decided.</returns>
    Task<string> GetBlockerAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds what keeps a draft change order from being submitted, such as an approval policy that leaves nobody to decide it.
/// <see cref="IChangeOrderService"/> asks every check under the project's lock, before the change order moves. Register one
/// with <c>services.AddChangeOrderSubmitCheck&lt;T&gt;()</c>.
/// </summary>
public interface IChangeOrderSubmitCheck
{
    /// <summary>
    /// Finds why a change order can't be submitted now.
    /// </summary>
    /// <param name="project">Its project.</param>
    /// <param name="changeOrder">The change order, still a draft.</param>
    /// <param name="requester">Who submits it, or <see langword="null"/> when a workflow does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when this check lets it be submitted.</returns>
    Task<string> GetBlockerAsync(Project project, ChangeOrder changeOrder, ClaimsPrincipal requester, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hears about projects after each change is saved, such as to start workflows or bill a milestone. Register one with
/// <c>services.AddProjectObserver&lt;T&gt;()</c>.
/// </summary>
public interface IProjectObserver
{
    /// <summary>
    /// Called after a project is created.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnCreatedAsync(Project project, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a project's status changes.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="previous">Its status before.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a project is closed.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a task's status changes.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="task">The task.</param>
    /// <param name="previous">Its status before.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a recalculation moved a task's dates.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="task">The task, with its new dates.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnTaskRescheduledAsync(Project project, ProjectTask task, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when a milestone is achieved. One that is reopened and achieved again isn't told a second time: what
    /// follows whether a milestone is achieved uses <see cref="OnTaskStatusChangedAsync"/>.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="milestone">The milestone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when a project's actuals reach a share of its budget.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="percent">The threshold, in percent.</param>
    /// <param name="summary">The budget and actuals.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnBudgetThresholdReachedAsync(Project project, int percent, ProjectBudgetSummary summary, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a baseline is captured.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="baseline">The baseline.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnBaselineCapturedAsync(Project project, ProjectBaseline baseline, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a change order moves on its life cycle.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
