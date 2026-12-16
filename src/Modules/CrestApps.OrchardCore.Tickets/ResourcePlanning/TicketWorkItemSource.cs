using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Tickets.ResourcePlanning;

/// <summary>
/// Tickets with planned dates as resource planning's demand (plan M12 J): a ticket assigned to a person, with a planned
/// start, takes its estimate of their time from that start. The viewer sees the tickets the ticket scope lets them see
/// (<see cref="ITicketAccessService"/>, <see cref="TicketScopeFilter"/>); the others are busy time. Giving a ticket to
/// a person goes through the ticket service, which checks the assigner may.
/// </summary>
internal sealed class TicketWorkItemSource : IWorkItemSource
{
    private static readonly TicketStatusCategory[] _open = [TicketStatusCategory.New, TicketStatusCategory.Open, TicketStatusCategory.Pending, TicketStatusCategory.OnHold];

    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly ITicketAccessService _access;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public TicketWorkItemSource(
        ISession session,
        IContentManager contentManager,
        ITicketAccessService access,
        IServiceProvider services,
        IStringLocalizer<TicketWorkItemSource> stringLocalizer)
    {
        _session = session;
        _contentManager = contentManager;
        _access = access;
        _services = services;
        S = stringLocalizer;
    }

    public string Kind => TicketsConstants.RecordKind;

    public LocalizedString DisplayName => S["Tickets"];

    public async Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var userIds = query.People.Select(person => person.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        // Tickets have no work role, so they are never role demands; a filter on a project leaves them out.
        if (userIds.Length == 0 || !query.Parent.IsEmpty)
        {
            return [];
        }

        var from = query.FromUtc;
        var to = query.ToUtc;
        var tickets = _session.Query<ContentItem, TicketIndex>(index =>
            index.AssigneeId.IsIn(userIds)
            && index.EstimatedStartUtc != null
            && index.EstimatedStartUtc < to
            && index.EstimatedEndUtc > from
            && index.MergedIntoId == null);

        if (!query.IncludeClosed)
        {
            tickets = tickets.Where(index => index.StatusCategory.IsIn(_open));
        }

        if (!string.IsNullOrEmpty(query.AccountId))
        {
            var accountId = query.AccountId;

            tickets = tickets.Where(index => index.AccountId == accountId);
        }

        var items = await tickets.OrderBy(index => index.EstimatedStartUtc).ThenBy(index => index.Id).Take(ResourcePlanningConstants.MaxWorkItems).ListAsync(cancellationToken);

        return await SummariesAsync(items, query.People, viewer, cancellationToken);
    }

    public async Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        var wanted = (ids ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Take(ResourcePlanningConstants.MaxWorkItems).ToArray();

        if (wanted.Length == 0)
        {
            return [];
        }

        return await SummariesAsync(await _contentManager.GetAsync(wanted, VersionOptions.Latest), [], viewer, cancellationToken);
    }

    public async Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
    {
        var scoped = await _access.ApplyScopeAsync(viewer, new TicketQuery { Search = text, Categories = [.. _open], Take = Math.Clamp(take, 1, 100) }, cancellationToken);

        if (scoped is null)
        {
            return [];
        }

        var (tickets, _) = await _services.GetRequiredService<ITicketService>().ListAsync(scoped, cancellationToken);

        return [.. (await SummariesAsync(tickets, [], viewer, cancellationToken)).Where(item => item.CanView)];
    }

    public async Task<WorkItemAssignResult> AssignAsync(string id, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);

        if (string.IsNullOrEmpty(id) || actor is null || await _contentManager.GetAsync(id, VersionOptions.Latest) is not { } ticket || !ticket.Has<TicketPart>()
            || !await _access.CanAsync(actor, ticket, TicketOperation.Assign, cancellationToken))
        {
            return new WorkItemAssignResult { Errors = [S["You may not assign this ticket."]] };
        }

        if (string.IsNullOrEmpty(person.UserId))
        {
            return new WorkItemAssignResult { Errors = [S["A ticket is assigned to a user; this person has no user account."]] };
        }

        var actorId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _services.GetRequiredService<ITicketService>().UpdateAsync(id, new TicketUpdate { AssigneeId = person.UserId }, TicketActor.User(actorId, actor.Identity?.Name), cancellationToken);

        return result.Succeeded ? new WorkItemAssignResult() : new WorkItemAssignResult { Errors = result.Errors };
    }

    private async Task<IReadOnlyList<WorkItemSummary>> SummariesAsync(IEnumerable<ContentItem> tickets, IReadOnlyList<WorkItemPerson> people, ClaimsPrincipal viewer, CancellationToken cancellationToken)
    {
        var scope = viewer is null ? null : await _access.ApplyScopeAsync(viewer, new TicketQuery(), cancellationToken);
        var staffByUser = people
            .Where(person => !string.IsNullOrEmpty(person.UserId))
            .GroupBy(person => person.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().StaffMemberId, StringComparer.Ordinal);
        var summaries = new List<WorkItemSummary>();

        foreach (var ticket in tickets)
        {
            if (!ticket.TryGet<TicketPart>(out var part) || part.EstimatedStartUtc is not { } start)
            {
                continue;
            }

            var summary = new WorkItemSummary
            {
                Item = new RecordRef(Kind, ticket.ContentItemId),
                Number = part.Number,
                Title = ticket.DisplayText,
                Url = $"~/Admin/ticket/{ticket.ContentItemId}",
                AccountId = part.AccountId,
                Assignees = string.IsNullOrEmpty(part.AssigneeId) ? [] : [new WorkItemPerson(staffByUser.GetValueOrDefault(part.AssigneeId), part.AssigneeId)],
                StartUtc = start,
                EndUtc = start.AddMinutes(Math.Max(part.EstimatedMinutes ?? 0, 1)),
                EffortMinutes = Math.Max(part.EstimatedMinutes ?? 0, 0),
                Status = StatusOf(part),
                CanView = TicketScopeFilter.Allows(scope, part.DeskId, part.TeamId, part.AssigneeId),
            };

            summaries.Add(summary.CanView ? summary : summary.Mask());
        }

        return summaries;
    }

    private static WorkItemStatus StatusOf(TicketPart part)
        => !string.IsNullOrEmpty(part.MergedIntoId)
            ? WorkItemStatus.Cancelled
            : part.StatusCategory switch
            {
                TicketStatusCategory.New => WorkItemStatus.Planned,
                TicketStatusCategory.Solved or TicketStatusCategory.Closed => WorkItemStatus.Done,
                _ => WorkItemStatus.InProgress,
            };
}

/// <summary>
/// Releases the allocations of a ticket that no longer needs anyone's time (plan M12 D): solved, closed, merged into
/// another or deleted.
/// </summary>
internal sealed class TicketAllocationReleaser : ITicketObserver
{
    // Resolved when used: the allocation service reaches services that call the observers of this record.
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public TicketAllocationReleaser(IServiceProvider services, IStringLocalizer<TicketAllocationReleaser> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    public async Task StatusChangedAsync(ContentItem ticket, TicketStatus previous, TicketStatus current, CancellationToken cancellationToken = default)
    {
        if (current?.Category is TicketStatusCategory.Solved or TicketStatusCategory.Closed)
        {
            await _services.GetRequiredService<IAllocationService>().ReleaseForWorkItemAsync(new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId), S["The ticket was solved or closed."], cancellationToken);
        }
    }

    public Task MergedAsync(ContentItem ticket, ContentItem into, CancellationToken cancellationToken = default)
        => _services.GetRequiredService<IAllocationService>().ReleaseForWorkItemAsync(new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId), S["The ticket was merged into another."], cancellationToken);

    public Task DeletedAsync(ContentItem ticket, CancellationToken cancellationToken = default)
        => _services.GetRequiredService<IAllocationService>().ReleaseForWorkItemAsync(new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId), S["The ticket was deleted."], cancellationToken);
}

/// <summary>
/// With Resource Planning on, tickets with planned dates are demand on the planning board.
/// </summary>
[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]
public sealed class ResourcePlanningStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkItemSource<TicketWorkItemSource>(TicketsConstants.RecordKind);
        services.AddTicketObserver<TicketAllocationReleaser>();
    }
}
