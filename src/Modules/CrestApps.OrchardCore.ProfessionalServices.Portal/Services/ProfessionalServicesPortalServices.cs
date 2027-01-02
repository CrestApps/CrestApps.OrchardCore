using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// A section of the portal page: the item of the account menu (<c>/account</c>) it shows, what it is for and who sees it.
/// Registered with <see cref="ProfessionalServicesPortalServiceCollectionExtensions.AddProfessionalServicesPortalSection"/>, or with
/// <see cref="ProfessionalServicesPortalServiceCollectionExtensions.AddProfessionalServicesPortalPage"/> for a page only the portal puts in that menu.
/// </summary>
public sealed class ProfessionalServicesPortalSection
{
    /// <summary>
    /// Gets or sets the section's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the id of the account menu's item the section shows.
    /// </summary>
    public string MenuItemId { get; set; }

    /// <summary>
    /// Gets or sets the section's title, or <see langword="null"/> for the menu item's.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Title { get; set; }

    /// <summary>
    /// Gets or sets what the section is for.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Description { get; set; }

    /// <summary>
    /// Gets or sets whether only an account's portal administrators see it.
    /// </summary>
    public bool AdministratorsOnly { get; set; }

    /// <summary>
    /// Gets or sets its position in the portal.
    /// </summary>
    public double Position { get; set; }

    /// <summary>
    /// Gets or sets the position in the account menu the portal adds the page at, or <see langword="null"/> when the module
    /// that owns the page adds it there.
    /// </summary>
    public string AccountMenuPosition { get; set; }

    /// <summary>
    /// Gets or sets the Font Awesome classes of the menu item, for a page the portal adds.
    /// </summary>
    public string Icon { get; set; }

    /// <summary>
    /// Gets or sets where the menu item leads, application-relative (<c>~/...</c>), for a page the portal adds.
    /// </summary>
    public string Url { get; set; }
}

/// <summary>
/// A tile of the portal page: a section and the account menu's item it shows.
/// </summary>
/// <param name="Section">The section.</param>
/// <param name="Item">The menu item, whose title, icon and link the tile takes.</param>
public sealed record ProfessionalServicesPortalTile(ProfessionalServicesPortalSection Section, MenuItem Item);

/// <summary>
/// The sections of the portal page.
/// </summary>
public sealed class ProfessionalServicesPortalOptions
{
    /// <summary>
    /// Gets the sections, by name.
    /// </summary>
    public Dictionary<string, ProfessionalServicesPortalSection> Sections { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the tiles of the portal page, in order: the sections the viewer may see whose page is in their account menu.
    /// </summary>
    /// <param name="accountMenu">The account menu, as built for the viewer.</param>
    /// <param name="isAdministrator">Whether the viewer administers their account.</param>
    /// <returns>The tiles.</returns>
    public IReadOnlyList<ProfessionalServicesPortalTile> CreateTiles(IEnumerable<MenuItem> accountMenu, bool isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(accountMenu);

        var items = accountMenu
            .Where(item => !string.IsNullOrEmpty(item.Id) && !string.IsNullOrEmpty(item.Href))
            .ToLookup(item => item.Id, StringComparer.Ordinal);

        return
        [
            .. Sections.Values
                .Where(section => (!section.AdministratorsOnly || isAdministrator) && items.Contains(section.MenuItemId))
                .OrderBy(section => section.Position)
                .Select(section => new ProfessionalServicesPortalTile(section, items[section.MenuItemId].First())),
        ];
    }
}

/// <summary>
/// Who a signed-in user is to the portal: their account, and whether they administer it.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="UserName">Their name.</param>
/// <param name="AccountId">Their account, or <see langword="null"/>.</param>
/// <param name="AccountName">Its name.</param>
/// <param name="IsAdministrator">Whether they are a portal administrator of the account.</param>
public sealed record ProfessionalServicesPortalViewer(string UserId, string UserName, string AccountId, string AccountName, bool IsAdministrator);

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

/// <summary>
/// The account setting that shares an account's requests with all its members in the portal.
/// </summary>
internal sealed class ProfessionalServicesPortalTicketSharing : ITicketPortalAccountSharing
{
    private readonly IContentManager _contentManager;

    public ProfessionalServicesPortalTicketSharing(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    public async Task<bool> SharesTicketsWithMembersAsync(string accountId, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(accountId)
            && await _contentManager.GetAsync(accountId, VersionOptions.Published) is { } account
            && account.TryGet<ProfessionalServicesPortalAccountPart>(out var part)
            && part.ShareTicketsWithMembers;
}
