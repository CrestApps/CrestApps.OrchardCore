using System.Security.Claims;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Memberships.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Memberships.Controllers;

/// <summary>
/// Commerce › Memberships: who's a member of what, until when, the people each covers and their cards, ending one early,
/// and the front-desk check-in.
/// </summary>
[Admin("memberships/{action}/{itemId?}", "Memberships{action}")]
public sealed class MembershipsAdminController : Controller
{
    private readonly IMembershipStore _memberships;
    private readonly MembershipService _service;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;

    /// <summary>
    /// The number of latest check-ins a membership's page shows.
    /// </summary>
    internal const int RecentVisits = 10;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public MembershipsAdminController(
        IMembershipStore memberships,
        MembershipService service,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IHtmlLocalizer<MembershipsAdminController> htmlLocalizer,
        IStringLocalizer<MembershipsAdminController> stringLocalizer)
    {
        _memberships = memberships;
        _service = service;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("memberships", "Memberships")]
    public async Task<IActionResult> Index(string q, MembershipStatus? status, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, memberships) = await _memberships.PageAsync(q, status, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (status is not null)
        {
            routeData.Values.TryAdd("status", status.ToString());
        }

        var model = new MembershipsIndexViewModel
        {
            Search = q,
            Status = status,
            List = new AdminListContext<Membership>
            {
                Source = memberships,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        };

        // The status filter renders at the end of the list's toolbar.
        var statuses = new List<SelectListItem>
        {
            new(S["Every membership"], string.Empty, status is null),
            new(S["Active"], nameof(MembershipStatus.Active), status == MembershipStatus.Active),
            new(S["Expired"], nameof(MembershipStatus.Expired), status == MembershipStatus.Expired),
            new(S["Ended early"], nameof(MembershipStatus.Revoked), status == MembershipStatus.Revoked),
        };

        model.List.ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync("Memberships", "memberships-filter", new AdminListFilter("status", statuses, S["Filter by status"], S["Status"]));

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> End(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships))
        {
            return Forbid();
        }

        if (await _memberships.FindByIdAsync(itemId) is not { Status: MembershipStatus.Active } membership)
        {
            return NotFound();
        }

        await _service.EndAsync(membership, MembershipStatus.Revoked, S["Ended by {0}.", User.Identity?.Name], HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The membership was ended, and its member taken out of its roles."]);

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Detail(string itemId, [FromServices] IMembershipVisitStore visits, [FromServices] IPartyDirectory directory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships))
        {
            return Forbid();
        }

        if (await _memberships.FindByIdAsync(itemId) is not { } membership)
        {
            return NotFound();
        }

        // A membership from before cards gets them the first time it's shown.
        await _service.EnsureCardsAsync(membership, HttpContext.RequestAborted);

        var parties = (membership.Members ?? []).Where(member => !member.Party.IsEmpty).Select(member => member.Party).Distinct().ToList();

        return View(new MembershipDetailViewModel
        {
            Membership = membership,
            Visits = await visits.ListByMembershipAsync(membership.ItemId, RecentVisits, HttpContext.RequestAborted),
            PartyNames = parties.Count == 0 ? new Dictionary<PartyRef, string>() : await directory.GetNamesAsync(parties, HttpContext.RequestAborted),
        });
    }

    [HttpPost]
    public async Task<IActionResult> AddMember(string itemId, string name, string party, [FromServices] IPartyDirectory directory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships))
        {
            return Forbid();
        }

        if (await _memberships.FindByIdAsync(itemId) is not { } membership)
        {
            return NotFound();
        }

        // Only a party that exists is linked: a value posted by hand can't link a person to nobody.
        var linked = default(PartyRef);
        string partyName = null;

        if (PartyRef.TryParse(party, out var chosen) && await directory.GetNameAsync(chosen, HttpContext.RequestAborted) is { Length: > 0 } found)
        {
            linked = chosen;
            partyName = found;
        }

        name = string.IsNullOrWhiteSpace(name) ? partyName : name;

        if (string.IsNullOrWhiteSpace(name))
        {
            await _notifier.ErrorAsync(H["Give the person's name, or choose who they are."]);
        }
        else if (MembershipService.Covers(membership, linked))
        {
            await _notifier.ErrorAsync(H["{0} is on this membership already.", partyName]);
        }
        else if (await _service.AddMemberAsync(membership, name, linked, HttpContext.RequestAborted) is null)
        {
            await _notifier.ErrorAsync(H["The membership covers {0} people already, or has ended.", Math.Max(1, membership.MaxPeople)]);
        }
        else
        {
            await _notifier.SuccessAsync(H["{0} was added, with their own card.", name.Trim()]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveMember(string itemId, string memberId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships))
        {
            return Forbid();
        }

        if (await _memberships.FindByIdAsync(itemId) is not { } membership)
        {
            return NotFound();
        }

        if (await _service.RemoveMemberAsync(membership, memberId, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The person was taken off the membership; their card no longer works."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    public async Task<IActionResult> CheckIn()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.CheckInMembers))
        {
            return Forbid();
        }

        return View(new MembershipCheckInViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> CheckIn(MembershipCheckInViewModel model, [FromServices] MembershipCheckInService checkIn)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.CheckInMembers))
        {
            return Forbid();
        }

        var result = await checkIn.CheckInAsync(model.Card, User.Identity?.Name, HttpContext.RequestAborted);

        // The box is cleared for the next card, and the outcome shown above it.
        ModelState.Clear();

        return View(new MembershipCheckInViewModel
        {
            Result = result,
            CanManage = await _authorizationService.AuthorizeAsync(User, MembershipsPermissions.ManageMemberships),
        });
    }
}

/// <summary>
/// The signed-in customer's memberships, on the storefront account: the ones they bought and the ones they are one of
/// the people of. The list is the <c>AccountMemberships</c> shape, so a theme can override it. Each membership's card
/// page shows the member cards; its buyer adds and takes off the people it covers there.
/// </summary>
[Authorize]
public sealed class AccountMembershipsController : Controller
{
    private readonly IMembershipStore _memberships;
    private readonly MembershipService _service;
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public AccountMembershipsController(
        IMembershipStore memberships,
        MembershipService service,
        IShapeFactory shapeFactory,
        INotifier notifier,
        IHtmlLocalizer<AccountMembershipsController> htmlLocalizer)
    {
        _memberships = memberships;
        _service = service;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [HttpGet("account/memberships", Name = "AccountMemberships")]
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var bought = await _memberships.ListByUserAsync(userId, HttpContext.RequestAborted);
        var covered = await _memberships.ListByPersonAsync(userId, HttpContext.RequestAborted);

        return View(await _shapeFactory.CreateAsync<AccountMembershipsViewModel>("AccountMemberships", model =>
        {
            model.Memberships = [.. bought.Concat(covered).DistinctBy(membership => membership.ItemId).OrderBy(membership => membership.Status).ThenByDescending(membership => membership.CreatedUtc)];
            model.UserId = userId;
        }));
    }

    [HttpGet("account/memberships/{itemId}/card", Name = "AccountMembershipCard")]
    public async Task<IActionResult> Card(string itemId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (await _memberships.FindByIdAsync(itemId) is not { } membership || !CanSee(membership, userId))
        {
            return NotFound();
        }

        await _service.EnsureCardsAsync(membership, HttpContext.RequestAborted);

        var isBuyer = membership.UserId == userId;
        var cards = new List<MembershipCardViewModel>();

        // The buyer sees every card; a person the membership covers sees their own.
        if (isBuyer)
        {
            cards.Add(new MembershipCardViewModel { Name = membership.UserName, CardNumber = membership.CardNumber, QrSvg = MembershipCardImages.ToSvg(membership.CardNumber) });
        }

        foreach (var member in membership.Members ?? [])
        {
            if (isBuyer || IsUser(member, userId))
            {
                cards.Add(new MembershipCardViewModel { MemberId = member.MemberId, Name = member.Name, CardNumber = member.CardNumber, QrSvg = MembershipCardImages.ToSvg(member.CardNumber) });
            }
        }

        return View(new AccountMembershipCardViewModel
        {
            Membership = membership,
            Cards = cards,
            IsBuyer = isBuyer,
            CanAddPeople = isBuyer && membership.Status == MembershipStatus.Active && (membership.Members?.Count ?? 0) + 1 < Math.Max(1, membership.MaxPeople),
        });
    }

    [HttpPost("account/memberships/{itemId}/people")]
    [RateLimitGroup(MembershipsConstants.PeopleRateLimitGroup)]
    public async Task<IActionResult> AddPerson(string itemId, string name)
    {
        if (await _memberships.FindByIdAsync(itemId) is not { } membership || membership.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier))
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            await _notifier.ErrorAsync(H["Give the person's name."]);
        }
        else if (await _service.AddMemberAsync(membership, name, default, HttpContext.RequestAborted) is null)
        {
            await _notifier.ErrorAsync(H["Your membership covers {0} people already.", Math.Max(1, membership.MaxPeople)]);
        }
        else
        {
            await _notifier.SuccessAsync(H["{0} was added, with their own card.", name.Trim()]);
        }

        return RedirectToAction(nameof(Card), new { itemId });
    }

    [HttpPost("account/memberships/{itemId}/people/{memberId}/remove")]
    [RateLimitGroup(MembershipsConstants.PeopleRateLimitGroup)]
    public async Task<IActionResult> RemovePerson(string itemId, string memberId)
    {
        if (await _memberships.FindByIdAsync(itemId) is not { } membership || membership.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier))
        {
            return NotFound();
        }

        if (await _service.RemoveMemberAsync(membership, memberId, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The person was taken off your membership; their card no longer works."]);
        }

        return RedirectToAction(nameof(Card), new { itemId });
    }

    private static bool CanSee(Membership membership, string userId)
        => !string.IsNullOrEmpty(userId) && (membership.UserId == userId || (membership.Members ?? []).Any(member => IsUser(member, userId)));

    private static bool IsUser(MembershipMember member, string userId)
        => member.Party.Kind == PartyKinds.User && member.Party.Id == userId;
}
