using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The projects a customer's portal user sees: those of the accounts the user is a member of, with the fields a customer
/// may read (number, name, status, dates), their milestones and the change orders sent for approval. Budgets, costs,
/// health comments, the team and internal tasks are never part of it. Only an account's administrators (billing access)
/// approve or reject a change order, once nothing at the provider still decides it first.
/// </summary>
public sealed class ProjectPortalService
{
    /// <summary>
    /// The most projects the portal lists.
    /// </summary>
    public const int MaxListed = 200;

    private readonly ISession _session;
    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly IChangeOrderService _changeOrders;
    private readonly IPartyMembershipService _membership;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectPortalService"/> class.
    /// </summary>
    public ProjectPortalService(
        ISession session,
        IProjectService projects,
        IProjectTaskService tasks,
        IChangeOrderService changeOrders,
        IPartyMembershipService membership,
        IStringLocalizer<ProjectPortalService> stringLocalizer)
    {
        _session = session;
        _projects = projects;
        _tasks = tasks;
        _changeOrders = changeOrders;
        _membership = membership;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the projects of the user's accounts, newest first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects.</returns>
    public async Task<IReadOnlyList<PortalProject>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        var accounts = await GetAccountIdsAsync(userId, PartyAccess.Member, cancellationToken);

        if (accounts.Count == 0)
        {
            return [];
        }

        var projects = await _session.Query<Project, ProjectIndex>(index => index.AccountId.IsIn(accounts), collection: ProjectsConstants.CollectionName)
            .OrderByDescending(index => index.Id)
            .Take(MaxListed)
            .ListAsync(cancellationToken);

        return [.. projects.Select(project => ToPortal(project, [], [], canDecide: false))];
    }

    /// <summary>
    /// Finds one project of the user's accounts with its milestones and change orders, or <see langword="null"/> when there
    /// is none the user may see.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    public async Task<PortalProject> FindAsync(string userId, string projectId, CancellationToken cancellationToken = default)
    {
        if (await FindVisibleAsync(userId, projectId, PartyAccess.Member, cancellationToken) is not { } project)
        {
            return null;
        }

        var milestones = (await _tasks.ListAsync(project.ItemId, cancellationToken))
            .Where(task => task.IsMilestone && task.Status != ProjectTaskStatus.Cancelled)
            .OrderBy(task => task.FinishUtc ?? task.StartUtc ?? DateTime.MaxValue)
            .ToList();

        // A draft is still being written by the provider; the customer sees what was sent for approval and after.
        var changeOrders = (await _changeOrders.ListAsync(project.ItemId, cancellationToken))
            .Where(changeOrder => changeOrder.Status != ChangeOrderStatus.Draft)
            .OrderByDescending(changeOrder => changeOrder.SubmittedUtc)
            .ToList();

        var canDecide = (await GetAccountIdsAsync(userId, PartyAccess.Billing, cancellationToken)).Contains(project.AccountId, StringComparer.Ordinal);

        var portal = ToPortal(project, milestones, changeOrders, canDecide);

        // What waits for a review at the provider is shown so, without its decision buttons. Nothing is decided any more on a
        // closed or cancelled project.
        foreach (var (shown, changeOrder) in portal.ChangeOrders.Zip(changeOrders).Where(pair => ProjectLifecycle.IsOpen(project.Status) && pair.Second.Status == ChangeOrderStatus.Submitted))
        {
            shown.WaitingForReview = await _changeOrders.GetDecisionBlockerAsync(changeOrder, userId, cancellationToken) is not null;
            shown.CanDecide = canDecide && !shown.WaitingForReview;
        }

        return portal;
    }

    /// <summary>
    /// Approves or rejects a change order waiting for approval, for an administrator of the project's account.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="userName">The user's name, recorded as who decided.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="approve">Whether to approve it.</param>
    /// <param name="note">Why, if the user says.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result; <see langword="null"/> when the user can't decide this change order.</returns>
    public async Task<ProjectResult<ChangeOrder>> DecideAsync(string userId, string userName, string projectId, string changeOrderId, bool approve, string note, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(changeOrderId) || await FindVisibleAsync(userId, projectId, PartyAccess.Billing, cancellationToken) is not { } project)
        {
            return null;
        }

        var changeOrder = (await _changeOrders.ListAsync(project.ItemId, cancellationToken))
            .FirstOrDefault(item => string.Equals(item.ItemId, changeOrderId, StringComparison.Ordinal));

        if (changeOrder is null || changeOrder.Status == ChangeOrderStatus.Draft)
        {
            return null;
        }

        if (changeOrder.Status != ChangeOrderStatus.Submitted)
        {
            return ProjectResult<ChangeOrder>.Failure(S["This change order was decided already."]);
        }

        if (!ProjectLifecycle.IsOpen(project.Status))
        {
            return ProjectResult<ChangeOrder>.Failure(S["This project is closed or cancelled, so its change orders can't be decided."]);
        }

        // The blocker is worded for the provider's staff; the customer only hears that it isn't their turn yet.
        if (await _changeOrders.GetDecisionBlockerAsync(changeOrder, userId, cancellationToken) is not null)
        {
            return ProjectResult<ChangeOrder>.Failure(S["This change order isn't ready for your decision yet."]);
        }

        var actor = string.IsNullOrWhiteSpace(userName) ? userId : userName;
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        return approve
            ? await _changeOrders.ApproveAsync(changeOrder.ItemId, userId, actor, trimmed, cancellationToken)
            : await _changeOrders.RejectAsync(changeOrder.ItemId, userId, actor, trimmed, cancellationToken);
    }

    private async Task<Project> FindVisibleAsync(string userId, string projectId, PartyAccess access, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(projectId) || await _projects.FindAsync(projectId, cancellationToken) is not { } project || string.IsNullOrEmpty(project.AccountId))
        {
            return null;
        }

        return (await GetAccountIdsAsync(userId, access, cancellationToken)).Contains(project.AccountId, StringComparer.Ordinal) ? project : null;
    }

    private async Task<List<string>> GetAccountIdsAsync(string userId, PartyAccess access, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. (await _membership.GetPartiesAsync(userId, access, cancellationToken) ?? [])
                .Where(party => !party.IsEmpty && string.Equals(party.Kind, PartyKinds.Account, StringComparison.Ordinal))
                .Select(party => party.Id)
                .Distinct(StringComparer.Ordinal)];

    // Only the fields a customer may read.
    private static PortalProject ToPortal(Project project, IReadOnlyList<ProjectTask> milestones, IReadOnlyList<ChangeOrder> changeOrders, bool canDecide)
        => new()
        {
            Id = project.ItemId,
            Number = project.Number,
            Name = project.Name,
            Status = project.Status,
            StartDate = project.StartDate,
            TargetEndDate = project.TargetEndDate,
            CanDecideChangeOrders = canDecide,
            Milestones = [.. milestones.Select(task => new PortalMilestone
            {
                Title = task.Title,
                DueUtc = task.FinishUtc ?? task.StartUtc,
                Done = task.Status == ProjectTaskStatus.Completed || task.AchievedUtc.HasValue,
            })],
            ChangeOrders = [.. changeOrders.Select(changeOrder => new PortalChangeOrder
            {
                Id = changeOrder.ItemId,
                Number = changeOrder.Number,
                Title = changeOrder.Title,
                Description = changeOrder.Description,
                EffortDeltaHours = Math.Round(changeOrder.EffortDeltaMinutes / 60m, 2, MidpointRounding.AwayFromZero),
                Status = changeOrder.Status,
                SubmittedUtc = changeOrder.SubmittedUtc,
                DecidedUtc = changeOrder.DecidedUtc,
            })],
        };
}

/// <summary>
/// A project as its customer sees it in the portal.
/// </summary>
public sealed class PortalProject
{
    /// <summary>Gets or sets the project's id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets its status.</summary>
    public ProjectStatus Status { get; set; }

    /// <summary>Gets or sets the day it starts.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the day it should end.</summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>Gets or sets a value indicating whether the user may approve or reject its change orders.</summary>
    public bool CanDecideChangeOrders { get; set; }

    /// <summary>Gets or sets its milestones.</summary>
    public IReadOnlyList<PortalMilestone> Milestones { get; set; } = [];

    /// <summary>Gets or sets its change orders sent for approval and after.</summary>
    public IReadOnlyList<PortalChangeOrder> ChangeOrders { get; set; } = [];
}

/// <summary>
/// A milestone of a project, as its customer sees it.
/// </summary>
public sealed class PortalMilestone
{
    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets when it is due, in UTC.</summary>
    public DateTime? DueUtc { get; set; }

    /// <summary>Gets or sets a value indicating whether it was reached.</summary>
    public bool Done { get; set; }
}

/// <summary>
/// A change order of a project, as its customer sees it: the scope and effort it changes, not its budget amount.
/// </summary>
public sealed class PortalChangeOrder
{
    /// <summary>Gets or sets its id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets what it changes.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets a value indicating whether the user may approve or reject it now.</summary>
    public bool CanDecide { get; set; }

    /// <summary>Gets or sets the hours of work it adds, or takes away when negative.</summary>
    public decimal EffortDeltaHours { get; set; }

    /// <summary>Gets or sets where it stands.</summary>
    public ChangeOrderStatus Status { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is still being reviewed, so it can't be approved or rejected here now.
    /// </summary>
    public bool WaitingForReview { get; set; }

    /// <summary>Gets or sets when it was sent for approval, in UTC.</summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>Gets or sets when it was decided, in UTC.</summary>
    public DateTime? DecidedUtc { get; set; }
}
