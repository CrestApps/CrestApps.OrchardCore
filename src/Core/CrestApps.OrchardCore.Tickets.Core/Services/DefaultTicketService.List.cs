using System.Linq.Expressions;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// The lists of tickets: what a user may view, narrowed by the filters of a query.
/// </summary>
public sealed partial class DefaultTicketService
{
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
            tickets = WithSearch(tickets, filter.Search.Trim());
        }

        if (query.TicketIds is not null)
        {
            // A value no id ever has, so an empty list matches nothing in an IN clause.
            string[] ids = query.TicketIds.Count > 0 ? [.. query.TicketIds] : ["\u0000"];
            tickets = tickets.Where(index => index.ContentItemId.IsIn(ids));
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
            var requester = filter.Requester.Trim();

            if (!PartyRef.TryParse(requester, out _) && requester.Contains('@'))
            {
                var email = TicketIndexProvider.NormalizeEmail(requester) ?? "\u0000";
                tickets = tickets.Where(index => index.RequesterEmail == email);
            }
            else
            {
                tickets = tickets.Where(index => index.Requester == requester);
            }
        }

        if (query.Requesters is not null)
        {
            // A value no ticket ever has, so an empty list matches nothing in an IN clause.
            string[] people = [.. query.Requesters, "\u0000"];
            string[] accounts = [.. query.Requesters.Select(AccountIdOf).Where(accountId => accountId is not null), "\u0000"];
            Expression<Func<TicketIndex, bool>> asked = index => index.Requester.IsIn(people) || index.AccountId.IsIn(accounts);
            Expression<Func<TicketIndex, bool>> named = null;

            foreach (var word in SearchWords.SplitAsTyped(query.RequesterName))
            {
                Expression<Func<TicketIndex, bool>> hasWord = index => index.RequesterName.Contains(word);

                named = IndexPredicates.AndAlso(named, hasWord);
            }

            tickets = tickets.Where(named is null ? asked : IndexPredicates.OrElse(asked, named));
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

    // A ticket's number, or words that are all in its subject: "wheels chair" finds "Chair wheels do not roll".
    private static IQuery<ContentItem, TicketIndex> WithSearch(IQuery<ContentItem, TicketIndex> tickets, string search)
    {
        var words = SearchWords.SplitAsTyped(search);

        if (words.Count == 1)
        {
            var text = words[0];

            return tickets.Where(index => index.Number == text || index.Subject.Contains(text));
        }

        foreach (var word in words)
        {
            tickets = tickets.Where(index => index.Subject.Contains(word));
        }

        return tickets;
    }

    // The account a requester is, whose people's tickets are all listed, or null for a person.
    private static string AccountIdOf(string requester)
        => PartyRef.TryParse(requester, out var party) && string.Equals(party.Kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase) ? party.Id : null;
}
