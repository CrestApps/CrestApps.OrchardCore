using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Bills a fixed-price project's milestones through its agreement: when a milestone is achieved, the agreement milestone
/// due on it becomes billable, and Agreement Billing puts it on an invoice, once. Projects makes no charge of its own.
/// </summary>
public sealed class ProjectMilestoneBillingService
{
    private readonly ProjectStore _projects;
    private readonly ProjectTaskStore _tasks;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementMilestoneService _milestones;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectMilestoneBillingService"/> class.
    /// </summary>
    public ProjectMilestoneBillingService(
        ProjectStore projects,
        ProjectTaskStore tasks,
        IAgreementManager agreements,
        IAgreementMilestoneService milestones,
        ILogger<ProjectMilestoneBillingService> logger)
    {
        _projects = projects;
        _tasks = tasks;
        _agreements = agreements;
        _milestones = milestones;
        _logger = logger;
    }

    /// <summary>
    /// Makes billable the agreement milestone due on a project milestone that was achieved. One that is billable or billed
    /// already is left as it is, so asking again changes nothing.
    /// </summary>
    /// <param name="taskId">The project milestone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the agreement milestone is billable, or billed.</returns>
    public async Task<bool> MarkBillableAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (await _tasks.FindByIdAsync(taskId, cancellationToken) is not { IsMilestone: true, AchievedUtc: not null } milestone
            || await FindDueAsync(milestone, cancellationToken) is not { } due)
        {
            return false;
        }

        var result = await _milestones.MarkAsync(due.AgreementId, due.MilestoneId, MilestoneStatus.Billable, cancellationToken: cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("The agreement milestone of the project milestone {TaskId} couldn't be made billable: {Errors}", taskId, string.Join(" ", result.Errors));
        }

        return result.Succeeded;
    }

    /// <summary>
    /// Makes pending again the agreement milestone due on a project milestone that was achieved and then reopened, so it
    /// isn't invoiced. One on an invoice already stays billed: that invoice is credited or voided instead.
    /// </summary>
    /// <param name="taskId">The project milestone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the agreement milestone doesn't wait to be invoiced any more.</returns>
    public async Task<bool> ReopenAsync(string taskId, CancellationToken cancellationToken = default)
    {
        // Achieved again since: it is billable after all.
        if (await _tasks.FindByIdAsync(taskId, cancellationToken) is not { IsMilestone: true, AchievedUtc: null } milestone
            || await FindDueAsync(milestone, cancellationToken) is not { } due)
        {
            return false;
        }

        var result = await _milestones.ReopenAsync(due.AgreementId, due.MilestoneId, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("The agreement milestone of the reopened project milestone {TaskId} couldn't be made pending again, so it may be invoiced: {Errors}", taskId, string.Join(" ", result.Errors));
        }

        return result.Succeeded;
    }

    // The agreement milestone a fixed-price project's milestone bills.
    private async Task<(string AgreementId, string MilestoneId)?> FindDueAsync(ProjectTask milestone, CancellationToken cancellationToken)
        => await _projects.FindByIdAsync(milestone.ProjectId, cancellationToken) is { BillingMethod: ProjectBillingMethod.FixedPrice, AgreementId.Length: > 0 } project
            && await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is { } agreement
            && agreement.Milestones?.Find(candidate => IsDueOn(candidate, milestone)) is { } due
                ? (agreement.ItemId, due.Id)
                : null;

    // An agreement milestone is due on a project milestone it names as Kind:Id (ProjectTask:...), by id or by number.
    internal static bool IsDueOn(AgreementMilestone candidate, ProjectTask milestone)
        => candidate.DueOn is { Length: > 0 } dueOn
            && (string.Equals(dueOn, ProjectTime.SourceRefOf(milestone.ItemId), StringComparison.Ordinal)
                || string.Equals(dueOn, milestone.ItemId, StringComparison.Ordinal)
                || string.Equals(dueOn, ProjectsConstants.RecordKinds.ProjectTask + ":" + milestone.Number, StringComparison.OrdinalIgnoreCase));
}
