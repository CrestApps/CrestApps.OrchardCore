using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// The portal's view of the accounts: who a user is to the portal, and the requests of an account waiting for one of its
/// administrators. Every list is filtered to the user's own account.
/// </summary>
public sealed class ProfessionalServicesPortalAccess
{
    // How many requests are read at a time while looking for those that wait for the viewer.
    private const int PageSize = 100;

    // An approval may hold a request in any status that isn't solved or closed: the ticket type names it, and without a
    // waiting status the request keeps the one it had.
    private static readonly TicketStatusCategory[] _unsolved =
    [
        TicketStatusCategory.New,
        TicketStatusCategory.Open,
        TicketStatusCategory.Pending,
        TicketStatusCategory.OnHold,
    ];

    private readonly IEnumerable<IAccountMemberService> _members;
    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketDesk> _desks;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesPortalAccess"/> class.
    /// </summary>
    public ProfessionalServicesPortalAccess(IEnumerable<IAccountMemberService> members, ITicketService tickets, ICatalog<TicketDesk> desks)
    {
        _members = members;
        _tickets = tickets;
        _desks = desks;
    }

    /// <summary>
    /// Gets who a user is to the portal, or <see langword="null"/> for a visitor.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The viewer.</returns>
    public async Task<ProfessionalServicesPortalViewer> GetViewerAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        if (_members.FirstOrDefault() is { } members
            && await members.FindAccountAsync(userId, cancellationToken) is { } account
            && account.TryGet<AccountMembersPart>(out var part)
            && part.FindMember(userId) is { } member)
        {
            return new ProfessionalServicesPortalViewer(userId, user.Identity?.Name, account.ContentItemId, account.DisplayText, member.Role == AccountMemberRole.Admin);
        }

        return new ProfessionalServicesPortalViewer(userId, user.Identity?.Name, null, null, false);
    }

    /// <summary>
    /// Lists every request of the viewer's account waiting for the viewer's approval, newest first. Only a portal
    /// administrator gets any, and only their own account's, on desks that serve customers.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<ContentItem>> ListApprovalsAsync(ProfessionalServicesPortalViewer viewer, CancellationToken cancellationToken = default)
    {
        if (viewer is not { IsAdministrator: true, AccountId.Length: > 0 })
        {
            return [];
        }

        var deskIds = (await _desks.GetAllAsync(cancellationToken)).Where(desk => desk.Audience == TicketDeskAudience.Customers).Select(desk => desk.ItemId).ToList();

        if (deskIds.Count == 0)
        {
            return [];
        }

        var query = new TicketScopedQuery
        {
            Query = new TicketQuery
            {
                AccountId = viewer.AccountId,
                Categories = [.. _unsolved],
                Sort = TicketSort.Created,
                Take = PageSize,
            },
            AllDeskIds = deskIds,
        };
        var waiting = new List<ContentItem>();
        int total;

        // The ticket index doesn't hold who a step waits for, so every unsolved request of the account is read and checked.
        do
        {
            (var tickets, total) = await _tickets.ListAsync(query, cancellationToken);

            if (tickets.Count == 0)
            {
                break;
            }

            waiting.AddRange(tickets.Where(ticket => IsWaitingFor(ticket, viewer)));
            query.Query.Skip += tickets.Count;
        }
        while (query.Query.Skip < total);

        // A request made meanwhile moves the last one of a page to the next page, where it is read again.
        return [.. waiting.DistinctBy(ticket => ticket.ContentItemId)];
    }

    /// <summary>
    /// Returns whether a request of the viewer's account waits for the viewer's decision.
    /// </summary>
    /// <param name="ticket">The request.</param>
    /// <param name="viewer">The viewer.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsWaitingFor(ContentItem ticket, ProfessionalServicesPortalViewer viewer)
        => viewer is { IsAdministrator: true }
            && ticket?.TryGet<TicketPart>(out var part) == true
            && string.Equals(part.AccountId, viewer.AccountId, StringComparison.Ordinal)
            && part.Approval?.Current is { } step
            && step.ApproverIds.Contains(viewer.UserId, StringComparer.Ordinal);
}
