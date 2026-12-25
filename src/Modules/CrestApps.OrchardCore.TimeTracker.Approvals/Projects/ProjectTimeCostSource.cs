using CrestApps.Core;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Projects;

/// <summary>
/// Gives a project the cost of the approved time logged on its tasks (plan M11 F, M13): each approved or posted entry at
/// the cost rate of its rate snapshot, or, for an entry no snapshot priced (a stage that isn't billed), at the cost
/// rate the resolver gives its person, role and stage on its day. Time not approved yet costs nothing here.
/// </summary>
internal sealed class ProjectTimeCostSource : IProjectCostSource
{
    private const string TimeEntryKind = "TimeEntry";

    private readonly IServiceProvider _services;
    private readonly IRateResolver _rates;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTimeCostSource"/> class. The time tracker and the time
    /// approval service are resolved when costs are read: both reach project budgets, and project budgets read every
    /// cost source, so taking them in the constructor makes a dependency cycle that never resolves.
    /// </summary>
    public ProjectTimeCostSource(IServiceProvider services, IRateResolver rates)
    {
        _services = services;
        _rates = rates;
    }

    public async Task<IReadOnlyList<ProjectCost>> GetCostsAsync(Project project, IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (taskIds is not { Count: > 0 })
        {
            return [];
        }

        var entries = await _services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery
        {
            Source = ProjectsConstants.TimeSource,
            SourceRefs = [.. taskIds.Select(ProjectTime.SourceRefOf)],
        }, cancellationToken);
        var approvals = new Dictionary<string, TimeApproval>(StringComparer.Ordinal);
        var costs = new List<ProjectCost>();

        foreach (var entry in entries.Where(entry => entry.ApprovalState is TimeEntryApprovalState.Approved or TimeEntryApprovalState.Posted && entry.EndUtc is not null))
        {
            var minutes = (int)Math.Round((entry.EndUtc.Value - entry.StartUtc).TotalMinutes, MidpointRounding.AwayFromZero);

            if (minutes <= 0)
            {
                continue;
            }

            var approval = await ApprovalOfAsync(entry, approvals, cancellationToken);
            var (rate, currency) = entry.TryGet<RateSnapshot>(out var snapshot) && snapshot.CostRate is { } cost
                ? (cost, snapshot.Currency)
                : await ResolveCostAsync(entry, approval, project, cancellationToken);

            costs.Add(new ProjectCost
            {
                SourceKind = TimeEntryKind,
                SourceId = entry.ItemId,
                TaskId = ProjectTime.TaskIdOf(entry.SourceRef),
                Category = ProjectCostCategory.Labor,
                Date = DateOnly.FromDateTime(entry.StartUtc),
                Minutes = minutes,
                Amount = CurrencyScale.Round(minutes / 60m * rate, currency ?? project.Currency),
                Currency = currency ?? project.Currency,
            });
        }

        return costs;
    }

    private async Task<TimeApproval> ApprovalOfAsync(TimeEntry entry, Dictionary<string, TimeApproval> approvals, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(entry.ApprovalId))
        {
            return null;
        }

        if (!approvals.TryGetValue(entry.ApprovalId, out var approval))
        {
            approvals[entry.ApprovalId] = approval = await _services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(entry.ApprovalId, cancellationToken);
        }

        return approval;
    }

    private async Task<(decimal Rate, string Currency)> ResolveCostAsync(TimeEntry entry, TimeApproval approval, Project project, CancellationToken cancellationToken)
    {
        var resolution = await _rates.ResolveAsync(new RateRequest
        {
            WorkStartUtc = entry.StartUtc,
            TimeZoneId = approval?.TimeZoneId,
            WorkRoleId = entry.WorkRoleId,
            TimeStageId = entry.StageId,
            StageBillable = false,
            Project = new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId),
            Currency = project.Currency,
            StaffMemberId = approval?.StaffMemberId,
        }, cancellationToken);

        return resolution?.CostRate is { } cost ? (cost.Amount, cost.Currency) : (0m, project.Currency);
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
        services.AddScoped<CrestApps.OrchardCore.TimeTracker.Approvals.Services.ITimeEntryRateScope, ProjectTimeRateScope>();
    }
}
