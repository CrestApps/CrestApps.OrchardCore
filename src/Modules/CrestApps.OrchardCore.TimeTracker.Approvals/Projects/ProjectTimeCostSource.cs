using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Projects;

/// <summary>
/// Gives a project the cost of the approved time logged on its tasks: each approved or posted entry at
/// the cost rate of its rate snapshot, or, for an entry no snapshot priced (a stage that isn't billed), at the cost
/// rate the resolver gives its person, role and stage on its day. Time not approved yet costs nothing here.
/// </summary>
internal sealed class ProjectTimeCostSource : IProjectCostSource
{
    private const string TimeEntryKind = "TimeEntry";

    private readonly Lazy<ITimeTrackerService> _tracker;
    private readonly Lazy<ITimeApprovalService> _approvals;
    private readonly IRateResolver _rates;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTimeCostSource"/> class. The time tracker and the time
    /// approval service are resolved when costs are read: both reach project budgets, and project budgets read every
    /// cost source, so taking them in the constructor makes a dependency cycle that never resolves.
    /// </summary>
    public ProjectTimeCostSource(Lazy<ITimeTrackerService> tracker, Lazy<ITimeApprovalService> approvals, IRateResolver rates)
    {
        _tracker = tracker;
        _approvals = approvals;
        _rates = rates;
    }

    public async Task<IReadOnlyList<ProjectCost>> GetCostsAsync(Project project, IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        var entries = await _tracker.Value.ListAsync(new TimeEntryQuery
        {
            Source = ProjectsConstants.TimeSource,
            SourceRefs = ProjectTime.SourceRefsOf(project.ItemId, taskIds),
        }, cancellationToken);
        var rates = new TimeEntryCosts(_approvals.Value, _rates);
        var costs = new List<ProjectCost>();

        foreach (var entry in entries)
        {
            var minutes = TimeEntryCosts.CostedMinutes(entry);

            if (minutes <= 0)
            {
                continue;
            }

            var (rate, currency) = await rates.CostRateOfAsync(entry, new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId), default, project.Currency, cancellationToken);

            costs.Add(new ProjectCost
            {
                SourceKind = TimeEntryKind,
                SourceId = entry.ItemId,
                TaskId = ProjectTime.TaskIdOf(entry.SourceRef),
                Category = ProjectCostCategory.Labor,
                Date = DateOnly.FromDateTime(entry.StartUtc),
                Minutes = minutes,
                Amount = CurrencyScale.Round(minutes / 60m * rate, currency),
                Currency = currency,
            });
        }

        return costs;
    }
}

/// <summary>
/// With Projects on, approved time logged on project tasks is a cost of the project.
/// </summary>
[RequireFeatures(ProjectsConstants.Features.Projects)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectCostSource<ProjectTimeCostSource>();
        services.AddScoped<ITimeEntryRateScope, ProjectTimeRateScope>();
    }
}
