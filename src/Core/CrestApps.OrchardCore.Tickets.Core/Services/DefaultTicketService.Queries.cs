using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <content>
/// Finding and listing tickets.
/// </content>
public sealed partial class DefaultTicketService
{
    /// <inheritdoc/>
    public async Task<ContentItem> FindByNumberAsync(string number)
    {
        if (string.IsNullOrWhiteSpace(number))
        {
            return null;
        }

        var trimmed = number.Trim();
        var index = await _session.QueryIndex<TicketIndex>(item => item.Number == trimmed).FirstOrDefaultAsync();

        return index is null ? null : await GetAsync(index.ContentItemId);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<ContentItem> Tickets, int Total)> ListAsync(TicketScopedQuery query, CancellationToken cancellationToken = default)
    {
        if (query?.Query is null)
        {
            return ([], 0);
        }

        var filter = query.Query;
        var userId = string.IsNullOrEmpty(query.UserId) ? "\u0000" : query.UserId;

        var tickets = _session.Query<ContentItem, TicketIndex>(TicketScopeFilter.ToPredicate(query));

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            tickets = tickets.Where(index => index.Number == search || index.Subject.Contains(search));
        }

        if (filter.DeskIds.Count > 0)
        {
            var desks = filter.DeskIds.ToArray();
            tickets = tickets.Where(index => index.DeskId.IsIn(desks));
        }

        if (filter.Categories.Count > 0)
        {
            var categories = filter.Categories.ToArray();
            tickets = tickets.Where(index => index.StatusCategory.IsIn(categories));
        }

        if (filter.StatusIds.Count > 0)
        {
            var statuses = filter.StatusIds.ToArray();
            tickets = tickets.Where(index => index.StatusId.IsIn(statuses));
        }

        if (filter.PriorityIds.Count > 0)
        {
            var priorities = filter.PriorityIds.ToArray();
            tickets = tickets.Where(index => index.PriorityId.IsIn(priorities));
        }

        if (filter.TeamIds.Count > 0)
        {
            var teamIds = filter.TeamIds.ToArray();
            tickets = tickets.Where(index => index.TeamId.IsIn(teamIds));
        }

        if (filter.ContentTypes.Count > 0)
        {
            var types = filter.ContentTypes.ToArray();
            tickets = tickets.Where(index => index.ContentType.IsIn(types));
        }

        if (string.Equals(filter.Assignee, TicketAssignees.Unassigned, StringComparison.OrdinalIgnoreCase))
        {
            tickets = tickets.Where(index => index.AssigneeId == null);
        }
        else if (!string.IsNullOrEmpty(filter.Assignee))
        {
            var assignee = string.Equals(filter.Assignee, TicketAssignees.Me, StringComparison.OrdinalIgnoreCase) ? userId : filter.Assignee;
            tickets = tickets.Where(index => index.AssigneeId == assignee);
        }

        if (!string.IsNullOrEmpty(filter.Requester))
        {
            var requester = filter.Requester;
            tickets = tickets.Where(index => index.Requester == requester);
        }

        if (!string.IsNullOrEmpty(filter.AccountId))
        {
            var accountId = filter.AccountId;
            tickets = tickets.Where(index => index.AccountId == accountId);
        }

        // A category and the categories below it: their paths hold its id.
        if (!string.IsNullOrEmpty(filter.CategoryId))
        {
            var segment = $"/{filter.CategoryId}/";
            tickets = tickets.Where(index => index.CategoryPath.Contains(segment));
        }

        if (filter.SolvedBeforeUtc is { } solvedBefore)
        {
            tickets = tickets.Where(index => index.SolvedUtc != null && index.SolvedUtc < solvedBefore);
        }

        if (filter.DueWithin is { } within)
        {
            var dueBy = _clock.UtcNow.Add(within);
            tickets = tickets.Where(index => index.NextDueUtc != null && index.NextDueUtc <= dueBy);
        }

        var total = await tickets.CountAsync(cancellationToken);

        // Every sort ends on the index row's id, so rows with equal values keep one order and a page never repeats or skips
        // a ticket. Due time sorts on a column that is never null (tickets with nothing due last), as SQL Server can't order
        // by a test for null.
        tickets = filter.Sort switch
        {
            TicketSort.Created => tickets.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id),
            TicketSort.Due => tickets.OrderBy(index => index.DueSortUtc).ThenBy(index => index.Id),
            TicketSort.Priority => tickets.OrderByDescending(index => index.PriorityRank).ThenByDescending(index => index.ModifiedUtc).ThenByDescending(index => index.Id),
            _ => tickets.OrderByDescending(index => index.ModifiedUtc).ThenByDescending(index => index.Id),
        };

        var page = await tickets
            .Skip(Math.Max(filter.Skip, 0))
            .Take(Math.Clamp(filter.Take, 1, 500))
            .ListAsync(cancellationToken);

        return ([.. page], total);
    }
}
