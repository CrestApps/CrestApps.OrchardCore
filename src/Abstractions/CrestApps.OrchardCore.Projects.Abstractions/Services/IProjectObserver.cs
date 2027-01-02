using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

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
