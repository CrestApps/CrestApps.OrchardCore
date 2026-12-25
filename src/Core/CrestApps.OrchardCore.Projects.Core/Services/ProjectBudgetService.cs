using CrestApps.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// A project's budget against its actuals: the budget lines, plus every cost the registered sources give (approved time
/// at cost, approved expenses, parts used). Costs in another currency than the project's are counted apart and left out
/// of the totals. The forecast is the actuals plus the labor budget's rate on the effort that remains.
/// </summary>
public sealed class ProjectBudgetService : IProjectBudgetService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly IEnumerable<IProjectCostSource> _sources;
    private readonly ProjectStore _projects;
    private readonly ICatalogManager<Project> _manager;
    private readonly ProjectTaskStore _tasks;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IEnumerable<IProjectObserver> _observers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectBudgetService"/> class.
    /// </summary>
    public ProjectBudgetService(
        IEnumerable<IProjectCostSource> sources,
        ProjectStore projects,
        ICatalogManager<Project> manager,
        ProjectTaskStore tasks,
        IDistributedLock locks,
        ISession session,
        IEnumerable<IProjectObserver> observers)
    {
        _sources = sources;
        _projects = projects;
        _manager = manager;
        _tasks = tasks;
        _locks = locks;
        _session = session;
        _observers = observers;
    }

    /// <inheritdoc/>
    public async Task<ProjectBudgetSummary> GetSummaryAsync(Project project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        var tasks = await _tasks.ListByProjectAsync(project.ItemId, cancellationToken);
        var taskIds = tasks.Select(task => task.ItemId).ToList();
        var costs = new List<ProjectCost>();

        foreach (var source in _sources)
        {
            costs.AddRange(await source.GetCostsAsync(project, taskIds, cancellationToken) ?? []);
        }

        var lines = project.BudgetLines ?? [];
        var counted = costs.Where(cost => string.IsNullOrEmpty(project.Currency) || string.IsNullOrEmpty(cost.Currency) || string.Equals(cost.Currency, project.Currency, StringComparison.OrdinalIgnoreCase)).ToList();
        var summary = new ProjectBudgetSummary
        {
            PlannedHours = lines.Sum(line => line.Hours),
            PlannedAmount = lines.Sum(line => line.Amount),
            ActualMinutes = counted.Where(cost => cost.Category == ProjectCostCategory.Labor).Sum(cost => cost.Minutes),
            ActualAmount = counted.Sum(cost => cost.Amount),
            ForeignCurrencyCosts = costs.Count - counted.Count,
            Costs = costs,
        };

        foreach (var category in Enum.GetValues<ProjectCostCategory>())
        {
            summary.PlannedByCategory[category] = lines.Where(line => line.Category == category).Sum(line => line.Amount);
            summary.ActualByCategory[category] = counted.Where(cost => cost.Category == category).Sum(cost => cost.Amount);
        }

        // The labor still to do, at the budget's own rate per hour (or the actual rate when the budget has no hours).
        var laborHours = lines.Where(line => line.Category == ProjectCostCategory.Labor).Sum(line => line.Hours);
        var laborAmount = summary.PlannedByCategory[ProjectCostCategory.Labor];
        var rate = laborHours > 0 ? laborAmount / laborHours : summary.ActualMinutes > 0 ? summary.ActualByCategory[ProjectCostCategory.Labor] / (summary.ActualMinutes / 60m) : 0m;
        var remainingHours = tasks.Where(task => task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled)).Sum(task => task.RemainingMinutes) / 60m;

        summary.ForecastAmount = CurrencyScale.Round(summary.ActualAmount + remainingHours * rate, project.Currency);

        return summary;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<int>> CheckThresholdsAsync(string projectId, CancellationToken cancellationToken = default)
    {
        Project project = null;
        ProjectBudgetSummary summary = null;

        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + projectId], _lockTimeout, _lockExpiration, async work =>
        {
            project = await work.ReadFreshAsync(() => _projects.FindByIdAsync(projectId, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (project is null || project.BudgetThresholdPercent <= 0)
            {
                return [];
            }

            summary = await GetSummaryAsync(project, cancellationToken);

            if (summary.PercentUsed is not { } used)
            {
                return [];
            }

            // The configured share, then every further 100%: each is told once.
            var reached = new List<int>();
            var thresholds = new[] { project.BudgetThresholdPercent, 100 }.Distinct().Where(percent => percent > 0).Order().ToList();

            project.ThresholdsReached ??= [];

            foreach (var percent in thresholds.Where(percent => used >= percent && !project.ThresholdsReached.Contains(percent)))
            {
                project.ThresholdsReached.Add(percent);
                reached.Add(percent);
            }

            if (reached.Count > 0)
            {
                await _manager.UpdateAsync(project, null, cancellationToken);
            }

            return (IReadOnlyList<int>)reached;
        }, cancellationToken);

        var told = locked.Value ?? [];

        foreach (var percent in told)
        {
            foreach (var observer in _observers)
            {
                await observer.OnBudgetThresholdReachedAsync(project, percent, summary, cancellationToken);
            }
        }

        return told;
    }
}
