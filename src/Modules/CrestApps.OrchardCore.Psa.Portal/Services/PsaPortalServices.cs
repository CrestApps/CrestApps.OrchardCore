using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Psa.Portal.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;
using OrchardCore.Users;
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.Psa.Portal.Services;

/// <summary>
/// A section of the portal page: where it leads and who sees it. Registered by the feature that owns the page it leads
/// to, with <see cref="PsaPortalServiceCollectionExtensions.AddPsaPortalSection"/>.
/// </summary>
public sealed class PsaPortalSection
{
    /// <summary>
    /// Gets or sets the section's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the section's title.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Title { get; set; }

    /// <summary>
    /// Gets or sets what the section is for.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Description { get; set; }

    /// <summary>
    /// Gets or sets the Font Awesome classes of its icon.
    /// </summary>
    public string Icon { get; set; }

    /// <summary>
    /// Gets or sets the page it leads to, application-relative (<c>~/...</c>).
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets whether only an account's portal administrators see it.
    /// </summary>
    public bool AdministratorsOnly { get; set; }

    /// <summary>
    /// Gets or sets its position in the portal.
    /// </summary>
    public double Position { get; set; }

    /// <summary>
    /// Gets or sets its position in the account menu (<c>/account</c>), or <see langword="null"/> to leave it out of the
    /// menu, when the module that owns the page already adds it there (Requests, Invoices, Account members).
    /// </summary>
    public string AccountMenuPosition { get; set; }
}

/// <summary>
/// The sections of the portal page.
/// </summary>
public sealed class PsaPortalOptions
{
    /// <summary>
    /// Gets the sections, by name.
    /// </summary>
    public Dictionary<string, PsaPortalSection> Sections { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Who a signed-in user is to the portal: their account, and whether they administer it.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="UserName">Their name.</param>
/// <param name="AccountId">Their account, or <see langword="null"/>.</param>
/// <param name="AccountName">Its name.</param>
/// <param name="IsAdministrator">Whether they are a portal administrator of the account.</param>
public sealed record PsaPortalViewer(string UserId, string UserName, string AccountId, string AccountName, bool IsAdministrator);

/// <summary>
/// The portal's view of the accounts: who a user is to the portal, and the requests of an account waiting for one of its
/// administrators. Every list is filtered to the user's own account.
/// </summary>
public sealed class PsaPortalAccess
{
    private const int MaxApprovals = 100;

    private readonly IEnumerable<IAccountMemberService> _members;
    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketDesk> _desks;

    /// <summary>
    /// Initializes a new instance of the <see cref="PsaPortalAccess"/> class.
    /// </summary>
    public PsaPortalAccess(IEnumerable<IAccountMemberService> members, ITicketService tickets, ICatalog<TicketDesk> desks)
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
    public async Task<PsaPortalViewer> GetViewerAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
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
            return new PsaPortalViewer(userId, user.Identity?.Name, account.ContentItemId, account.DisplayText, member.Role == AccountMemberRole.Admin);
        }

        return new PsaPortalViewer(userId, user.Identity?.Name, null, null, false);
    }

    /// <summary>
    /// Lists the requests of the viewer's account waiting for the viewer's approval, newest first. Only a portal
    /// administrator gets any, and only their own account's, on desks that serve customers.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<ContentItem>> ListApprovalsAsync(PsaPortalViewer viewer, CancellationToken cancellationToken = default)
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

        var (tickets, _) = await _tickets.ListAsync(new TicketScopedQuery
        {
            Query = new TicketQuery
            {
                AccountId = viewer.AccountId,
                Categories = [TicketStatusCategory.Pending, TicketStatusCategory.OnHold],
                Sort = TicketSort.Created,
                Take = MaxApprovals,
            },
            AllDeskIds = deskIds,
        }, cancellationToken);

        return [.. tickets.Where(ticket => IsWaitingFor(ticket, viewer))];
    }

    /// <summary>
    /// Returns whether a request of the viewer's account waits for the viewer's decision.
    /// </summary>
    /// <param name="ticket">The request.</param>
    /// <param name="viewer">The viewer.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsWaitingFor(ContentItem ticket, PsaPortalViewer viewer)
        => viewer is { IsAdministrator: true }
            && ticket?.TryGet<TicketPart>(out var part) == true
            && string.Equals(part.AccountId, viewer.AccountId, StringComparison.Ordinal)
            && part.Approval?.Current is { } step
            && step.ApproverIds.Contains(viewer.UserId, StringComparer.Ordinal);
}

/// <summary>
/// The account setting that shares an account's requests with all its members in the portal.
/// </summary>
internal sealed class PsaPortalTicketSharing : ITicketPortalAccountSharing
{
    private readonly IContentManager _contentManager;

    public PsaPortalTicketSharing(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    public async Task<bool> SharesTicketsWithMembersAsync(string accountId, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(accountId)
            && await _contentManager.GetAsync(accountId, VersionOptions.Published) is { } account
            && account.TryGet<PsaPortalAccountPart>(out var part)
            && part.ShareTicketsWithMembers;
}

/// <summary>
/// Requires a second sign-in factor of every portal administrator (an administrator of an account): Orchard Core's
/// two-factor feature sends one without a factor to set one up.
/// </summary>
internal sealed class PortalAdministratorTwoFactorHandler : ITwoFactorAuthenticationHandler
{
    private readonly UserManager<IUser> _userManager;
    private readonly IEnumerable<IAccountMemberService> _members;

    public PortalAdministratorTwoFactorHandler(UserManager<IUser> userManager, IEnumerable<IAccountMemberService> members)
    {
        _userManager = userManager;
        _members = members;
    }

    public async Task<bool> IsRequiredAsync(IUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var userId = await _userManager.GetUserIdAsync(user);

        return !string.IsNullOrEmpty(userId)
            && _members.FirstOrDefault() is { } members
            && await members.FindAccountAsync(userId) is { } account
            && account.TryGet<AccountMembersPart>(out var part)
            && part.FindMember(userId)?.Role == AccountMemberRole.Admin;
    }
}
