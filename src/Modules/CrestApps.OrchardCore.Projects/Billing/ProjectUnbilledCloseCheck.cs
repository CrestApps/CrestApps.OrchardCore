using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Keeps a project with billable work not invoiced from closing: its achieved billing milestones whose agreement
/// milestone was not made billable (it failed or was busy; it is tried again after this check), and the billable
/// ones Agreement Billing has not put on an invoice yet.
/// </summary>
internal sealed class ProjectUnbilledCloseCheck : IProjectCloseCheck
{
    private readonly IAgreementManager _agreements;

    internal readonly IStringLocalizer S;

    public ProjectUnbilledCloseCheck(IAgreementManager agreements, IStringLocalizer<ProjectUnbilledCloseCheck> stringLocalizer)
    {
        _agreements = agreements;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<ProjectCloseBlocker>> GetBlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(project.AgreementId) || await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is not { } agreement)
        {
            return [];
        }

        var unbilled = 0;
        var notBilled = new List<string>();
        var billsMilestones = project.BillingMethod == ProjectBillingMethod.FixedPrice;

        foreach (var milestone in tasks.Where(task => task.IsMilestone && task.BillingTrigger))
        {
            foreach (var due in (agreement.Milestones ?? []).Where(candidate => ProjectMilestoneBillingService.IsDueOn(candidate, milestone)))
            {
                if (due.Status == MilestoneStatus.Billable)
                {
                    // Agreement Billing leaves out a milestone of no amount, so it would wait forever.
                    unbilled += due.Amount > 0 ? 1 : 0;
                }
                else if (billsMilestones && due.Status == MilestoneStatus.Pending && milestone.AchievedUtc is not null)
                {
                    notBilled.Add(milestone.ItemId);
                }
            }
        }

        var blockers = new List<ProjectCloseBlocker>();

        if (notBilled.Count > 0)
        {
            // Making it billable failed or was busy: it is tried again once this request's work is saved.
            foreach (var taskId in notBilled.Distinct(StringComparer.Ordinal))
            {
                ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<ProjectMilestoneBillingService>().MarkBillableAsync(taskId));
            }

            blockers.Add(new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.UnbilledItems, S["{0} achieved milestones are not billed yet. Billing them was tried again; try closing the project again in a moment.", notBilled.Count], notBilled.Count));
        }

        if (unbilled > 0)
        {
            blockers.Add(new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.UnbilledItems, S["{0} billable milestones are not on an invoice yet.", unbilled], unbilled));
        }

        return blockers;
    }
}
