using CrestApps.OrchardCore.Projects.Models;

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
/// Finds what keeps a submitted change order from being decided now, such as an approval request its approvers have not
/// answered. <see cref="IChangeOrderService"/> asks every check under the project's lock before it approves or rejects,
/// so the project's page, the customer's portal and a workflow are held alike. Register one with
/// <c>services.AddChangeOrderDecisionCheck&lt;T&gt;()</c>.
/// </summary>
public interface IChangeOrderDecisionCheck
{
    /// <summary>
    /// Finds why a submitted change order can't be decided now.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, in words the provider and the customer may both read, or <see langword="null"/> when this check
    /// doesn't hold it.</returns>
    Task<string> GetBlockerAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default);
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
    /// Called once when a milestone is achieved.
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
