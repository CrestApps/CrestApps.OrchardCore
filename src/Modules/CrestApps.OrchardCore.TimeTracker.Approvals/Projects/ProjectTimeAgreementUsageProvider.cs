using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects;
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
/// Counts the time logged on project tasks against the hours of the agreement it is charged to, as
/// Tickets counts ticket time: every ended entry of a billable stage charged to the agreement, from when it is logged.
/// Time of a stage or a project that isn't billed by time, or on an invoice of its own, counts against nothing.
/// </summary>
internal sealed class ProjectTimeAgreementUsageProvider : IAgreementUsageProvider
{
    private readonly Lazy<ITimeTrackerService> _tracker;
    private readonly IEnumerable<ITimeEntryBillingRule> _billingRules;
    private readonly TimeStageBilling _billing;
    private readonly IAgreementVersionService _versions;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTimeAgreementUsageProvider"/> class. The time tracker and
    /// the billing rules are resolved when usage is read: its project task charge resolver reads agreement coverage, which reads every usage
    /// provider, so taking the tracker here makes a dependency cycle that never resolves.
    /// </summary>
    public ProjectTimeAgreementUsageProvider(
        Lazy<ITimeTrackerService> tracker,
        IEnumerable<ITimeEntryBillingRule> billingRules,
        TimeStageBilling billing,
        IAgreementVersionService versions)
    {
        _tracker = tracker;
        _billingRules = billingRules;
        _billing = billing;
        _versions = versions;
    }

    public string Name => "Projects";

    public async Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var tracker = _tracker.Value;
        var entries = new List<TimeEntry>();

        // Time logged after an earlier version ended and before it was renewed was charged to that version; it was done in
        // this one's days, so it counts here.
        foreach (var id in await _versions.ListIdsAsync(agreement, cancellationToken))
        {
            entries.AddRange(await tracker.ListAsync(new TimeEntryQuery
            {
                Source = ProjectsConstants.TimeSource,
                ChargedTo = new RecordRef(AgreementsConstants.RecordKind, id),
                FromUtc = fromUtc,
                ToUtc = toUtc,
            }, cancellationToken));
        }

        var usage = new List<AgreementUsage>();

        foreach (var entry in entries)
        {
            if (entry.EndUtc is not { } end
                || entry.StartUtc < fromUtc
                || entry.StartUtc >= toUtc
                || !string.IsNullOrEmpty(entry.BilledInvoiceId)
                || !await _billing.IsBillableAsync(entry.StageId, cancellationToken)
                || !await RecordBillsAsync(entry, cancellationToken))
            {
                continue;
            }

            usage.Add(new AgreementUsage
            {
                Source = Name,

                // The pieces of an entry cut around a break are one entry.
                EntryId = entry.OriginId ?? entry.ItemId,
                SourceRef = entry.SourceRef,
                Description = entry.Note,
                UserId = entry.UserId,
                UserName = entry.UserName,
                StartUtc = entry.StartUtc,
                Minutes = (end - entry.StartUtc).TotalMinutes,
            });
        }

        return usage;
    }

    // As posting asks them, so what isn't billed by time doesn't use up hours either.
    private async Task<bool> RecordBillsAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        foreach (var rule in _billingRules)
        {
            if (!await rule.IsBillableAsync(entry, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Prices time logged on a project or its tasks with the project's rate cards: posting puts the project in the rate
/// request, and prefers the project's currency between cards in several.
/// </summary>
internal sealed class ProjectTimeRateScope : ITimeEntryRateScope
{
    private readonly IProjectTaskService _tasks;
    private readonly IProjectService _projects;

    public ProjectTimeRateScope(IProjectTaskService tasks, IProjectService projects)
    {
        _tasks = tasks;
        _projects = projects;
    }

    public async Task ApplyAsync(TimeEntry entry, RateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(request);

        if (!string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
        {
            return;
        }

        var projectId = ProjectTime.ProjectIdOf(entry.SourceRef)
            ?? (ProjectTime.TaskIdOf(entry.SourceRef) is { } taskId ? (await _tasks.FindAsync(taskId, cancellationToken))?.ProjectId : null);

        if (string.IsNullOrEmpty(projectId))
        {
            return;
        }

        request.Project = new RecordRef(ProjectsConstants.RecordKinds.Project, projectId);

        if (await _projects.FindAsync(projectId, cancellationToken) is { } project)
        {
            request.PreferredCurrencies.Add(project.Currency);
        }
    }
}

/// <summary>
/// With Agreements on, project task time counts against the hours of the agreement it is charged to.
/// </summary>
[RequireFeatures(ProjectsConstants.Features.Projects, AgreementsConstants.Features.Agreements)]
public sealed class ProjectAgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgreementUsageProvider, ProjectTimeAgreementUsageProvider>();
    }
}
