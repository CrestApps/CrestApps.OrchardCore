using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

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

/// <summary>
/// Bills a billing-trigger milestone once it is achieved, after the achievement's unit of work, and takes that back when the
/// milestone is reopened before it is invoiced.
/// </summary>
internal sealed class ProjectMilestoneBillingObserver : IProjectObserver
{
    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
    {
        var isAchieved = task.Status == ProjectTaskStatus.Completed;

        if (!(isAchieved || previous == ProjectTaskStatus.Completed) || !task.IsMilestone || !task.BillingTrigger || project.BillingMethod != ProjectBillingMethod.FixedPrice || string.IsNullOrEmpty(project.AgreementId))
        {
            return Task.CompletedTask;
        }

        var taskId = task.ItemId;

        ShellScope.AddDeferredTask(scope =>
        {
            var billing = scope.ServiceProvider.GetRequiredService<ProjectMilestoneBillingService>();

            return isAchieved ? billing.MarkBillableAsync(taskId) : billing.ReopenAsync(taskId);
        });

        return Task.CompletedTask;
    }
}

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

/// <summary>
/// The bridge to Agreement Billing and Invoicing: fixed-price milestones billed through the project's agreement, and work not
/// invoiced keeping the project from closing.
/// </summary>
[Feature(ProjectsConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ProjectMilestoneBillingService>();
        services.AddProjectObserver<ProjectMilestoneBillingObserver>();
        services.AddProjectCloseCheck<ProjectUnbilledCloseCheck>();
        services.AddInvoiceGroupingPolicy<ProjectInvoiceGroupingPolicy>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillableItem>, ProjectBillableItemHandler>());
    }
}

/// <summary>
/// Groups billable items by their project, so each project is invoiced on its own; items of no project are
/// left to the default grouping.
/// </summary>
internal sealed class ProjectInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    public string Name => ProjectsConstants.RecordKinds.Project;

    public string GroupKeyOf(BillableItem item)
        => string.IsNullOrEmpty(item?.ProjectId) ? null : ProjectsConstants.RecordKinds.Project + ":" + item.ProjectId;
}

/// <summary>
/// Names the project of a billable item made for work on a project or one of its tasks, such as time posting's item of
/// time logged on a task, so billing review filters and groups it by project.
/// </summary>
internal sealed class ProjectBillableItemHandler : CatalogEntryHandlerBase<BillableItem>
{
    private readonly ProjectTaskStore _tasks;

    public ProjectBillableItemHandler(ProjectTaskStore tasks)
    {
        _tasks = tasks;
    }

    public override Task CreatingAsync(CreatingContext<BillableItem> context, CancellationToken cancellationToken = default)
        => NameProjectAsync(context.Model, cancellationToken);

    public override Task UpdatingAsync(UpdatingContext<BillableItem> context, CancellationToken cancellationToken = default)
        => NameProjectAsync(context.Model, cancellationToken);

    private async Task NameProjectAsync(BillableItem item, CancellationToken cancellationToken)
    {
        if (item is null || !string.IsNullOrEmpty(item.ProjectId) || item.Subject.IsEmpty)
        {
            return;
        }

        if (string.Equals(item.Subject.Kind, ProjectsConstants.RecordKinds.Project, StringComparison.Ordinal))
        {
            item.ProjectId = item.Subject.Id;
        }
        else if (string.Equals(item.Subject.Kind, ProjectsConstants.RecordKinds.ProjectTask, StringComparison.Ordinal)
            && await _tasks.FindByIdAsync(item.Subject.Id, cancellationToken) is { } task)
        {
            item.ProjectId = task.ProjectId;
        }
    }
}
