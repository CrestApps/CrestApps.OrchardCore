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
/// Bills a fixed-price project's milestones through its agreement (plan M11 G, W5): when a milestone is achieved, the
/// agreement milestone due on it becomes billable, and Agreement Billing puts it on an invoice, once. Agreements marks it
/// under the agreement's lock and only ever moves it forward, so achieving, retrying or racing bills it once.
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
    /// Makes billable the agreement milestone due on a project milestone that was achieved.
    /// </summary>
    /// <param name="taskId">The project milestone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agreement milestone's id, or <see langword="null"/> when none was made billable.</returns>
    public async Task<string> PostAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (await _tasks.FindByIdAsync(taskId, cancellationToken) is not { IsMilestone: true, AchievedUtc: not null } milestone
            || await _projects.FindByIdAsync(milestone.ProjectId, cancellationToken) is not { } project
            || project.BillingMethod != ProjectBillingMethod.FixedPrice
            || string.IsNullOrEmpty(project.AgreementId)
            || await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is not { } agreement
            || agreement.Milestones?.FirstOrDefault(candidate => IsDueOn(candidate, milestone)) is not { } due)
        {
            return null;
        }

        var result = await _milestones.MarkAsync(agreement.ItemId, due.Id, MilestoneStatus.Billable, cancellationToken: cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("The milestone {TaskId} couldn't be made billable on the agreement {AgreementId}; it is tried again when someone tries to close the project: {Errors}", taskId, agreement.ItemId, string.Join(" ", result.Errors));

            return null;
        }

        return due.Id;
    }

    // An agreement milestone is due on a project milestone it names as Kind:Id (ProjectTask:...), by id or by number.
    internal static bool IsDueOn(AgreementMilestone candidate, ProjectTask milestone)
        => candidate.DueOn is { Length: > 0 } dueOn
            && (string.Equals(dueOn, ProjectTime.SourceRefOf(milestone.ItemId), StringComparison.Ordinal)
                || string.Equals(dueOn, milestone.ItemId, StringComparison.Ordinal)
                || string.Equals(dueOn, ProjectsConstants.RecordKinds.ProjectTask + ":" + milestone.Number, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Bills a billing-trigger milestone once it is achieved, after the achievement's unit of work.
/// </summary>
internal sealed class ProjectMilestoneBillingObserver : IProjectObserver
{
    public Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
    {
        if (!milestone.BillingTrigger || project.BillingMethod != ProjectBillingMethod.FixedPrice || string.IsNullOrEmpty(project.AgreementId))
        {
            return Task.CompletedTask;
        }

        var taskId = milestone.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<ProjectMilestoneBillingService>().PostAsync(taskId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Keeps a project with billable work not invoiced from closing (plan M11 D rule 6): its achieved billing milestones
/// whose agreement milestone was not made billable (the agreement was busy or refused it; it is tried again after this
/// check), and those that are billable but not on an invoice yet.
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
                // Agreement Billing marks it billed once it is on an invoice, and leaves out one of no amount.
                if (due.Status == MilestoneStatus.Billable)
                {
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
            // Billing the achievement failed or was busy: it is tried again once this request's work is saved.
            foreach (var taskId in notBilled.Distinct(StringComparer.Ordinal))
            {
                ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<ProjectMilestoneBillingService>().PostAsync(taskId));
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
/// Groups billable items by their project (plan M17), so each project is invoiced on its own; items of no project are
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
