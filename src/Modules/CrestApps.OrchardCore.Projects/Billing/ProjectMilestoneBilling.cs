using System.Security.Cryptography;
using System.Text;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Bills a fixed-price project's milestones through its agreement (plan M11 G, W5): when a milestone is achieved, the
/// agreement milestone due on it becomes billable, as the billable item the agreement's own milestones make (same
/// source, so they are invoiced together). It runs under the agreement's billing lock and the item's id comes from the
/// agreement and milestone, so achieving, retrying or racing makes one item.
/// </summary>
public sealed class ProjectMilestoneBillingService
{
    /// <summary>
    /// The source type of the items, the agreement billing's own, so the agreement's invoice groups them.
    /// </summary>
    public const string SourceType = AgreementsConstants.RecordKind;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly ProjectStore _projects;
    private readonly ProjectTaskStore _tasks;
    private readonly IAgreementManager _agreements;
    private readonly IBillableItemManager _billableItems;
    private readonly IEnumerable<IAgreementObserver> _agreementObservers;
    private readonly IDistributedLock _locks;
    private readonly ILocalClock _localClock;
    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectMilestoneBillingService"/> class.
    /// </summary>
    public ProjectMilestoneBillingService(
        ProjectStore projects,
        ProjectTaskStore tasks,
        IAgreementManager agreements,
        IBillableItemManager billableItems,
        IEnumerable<IAgreementObserver> agreementObservers,
        IDistributedLock locks,
        ILocalClock localClock,
        ISession session,
        ILogger<ProjectMilestoneBillingService> logger)
    {
        _projects = projects;
        _tasks = tasks;
        _agreements = agreements;
        _billableItems = billableItems;
        _agreementObservers = agreementObservers;
        _locks = locks;
        _localClock = localClock;
        _session = session;
        _logger = logger;
    }

    /// <summary>
    /// Gives the id of the billable item of an agreement milestone: the same milestone always gives the same id.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="milestoneId">The agreement's milestone.</param>
    /// <returns>The id, 26 characters.</returns>
    public static string ItemIdOf(string agreementId, string milestoneId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"project-milestone:{agreementId}:{milestoneId}"));
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";

        return string.Create(26, hash, (span, bytes) =>
        {
            for (var index = 0; index < span.Length; index++)
            {
                span[index] = alphabet[bytes[index] % 32];
            }
        });
    }

    /// <summary>
    /// Makes billable the agreement milestone due on a project milestone that was achieved.
    /// </summary>
    /// <param name="taskId">The project milestone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The billable item's id, or <see langword="null"/> when nothing was billed.</returns>
    public async Task<string> PostAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (await _tasks.FindByIdAsync(taskId, cancellationToken) is not { IsMilestone: true, AchievedUtc: not null } milestone
            || await _projects.FindByIdAsync(milestone.ProjectId, cancellationToken) is not { } project
            || project.BillingMethod != ProjectBillingMethod.FixedPrice
            || string.IsNullOrEmpty(project.AgreementId))
        {
            return null;
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync("Agreements.Billing." + project.AgreementId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogWarning("The agreement {AgreementId} is being billed; the milestone {TaskId} is billed again when someone tries to close the project.", project.AgreementId, taskId);

            return null;
        }

        await using (locker)
        {
            if (await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is not { } agreement || string.IsNullOrEmpty(agreement.AccountId))
            {
                return null;
            }

            var due = agreement.Milestones?.FirstOrDefault(candidate => IsDueOn(candidate, milestone));

            if (due is null)
            {
                return null;
            }

            var id = ItemIdOf(agreement.ItemId, due.Id);

            if (due.Status != MilestoneStatus.Pending || await _billableItems.FindByIdAsync(id, cancellationToken) is not null)
            {
                return due.BillableItemId ?? id;
            }

            var item = await _billableItems.NewAsync(cancellationToken: cancellationToken);

            item.ItemId = id;
            item.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
            item.Kind = DocumentLineKind.Service;
            item.Date = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
            item.Description = $"{agreement.Number} {due.Name}".Trim();
            item.Quantity = 1;
            item.UnitCost = due.Amount;
            item.MarkupPercent = 0;
            item.Currency = agreement.Currency;
            item.SourceType = SourceType;
            item.SourceId = agreement.ItemId;
            item.AgreementId = agreement.ItemId;
            item.ProjectId = project.ItemId;
            item.Subject = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, milestone.ItemId);

            var validation = await _billableItems.ValidateAsync(item, cancellationToken);

            if (!validation.Succeeded)
            {
                _logger.LogWarning("The billable item of the milestone {TaskId} couldn't be made: {Errors}", taskId, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                return null;
            }

            await _billableItems.CreateAsync(item, cancellationToken);

            due.Status = MilestoneStatus.Billable;
            due.BillableItemId = id;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var observer in _agreementObservers)
            {
                await observer.OnMilestoneBillableAsync(agreement, due, cancellationToken);
            }

            return id;
        }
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
/// whose agreement milestone was not made billable (the billing failed or was busy; it is tried again after this check),
/// and its billed milestones whose items are not on an invoice yet.
/// </summary>
internal sealed class ProjectUnbilledCloseCheck : IProjectCloseCheck
{
    private readonly IAgreementManager _agreements;
    private readonly IBillableItemManager _billableItems;

    internal readonly IStringLocalizer S;

    public ProjectUnbilledCloseCheck(IAgreementManager agreements, IBillableItemManager billableItems, IStringLocalizer<ProjectUnbilledCloseCheck> stringLocalizer)
    {
        _agreements = agreements;
        _billableItems = billableItems;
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
                if (due.Status == MilestoneStatus.Billable && !string.IsNullOrEmpty(due.BillableItemId))
                {
                    if (await _billableItems.FindByIdAsync(due.BillableItemId, cancellationToken) is { InvoiceId: null or "" })
                    {
                        unbilled++;
                    }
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
            blockers.Add(new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.UnbilledItems, S["{0} billed milestones are not on an invoice yet.", unbilled], unbilled));
        }

        return blockers;
    }
}

/// <summary>
/// The bridge to Agreements and Invoicing: fixed-price milestones billed through the project's agreement, and work not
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
