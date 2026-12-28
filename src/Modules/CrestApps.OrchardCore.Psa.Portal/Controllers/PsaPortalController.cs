using CrestApps.OrchardCore.Psa.Portal.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Psa.Portal.Controllers;

/// <summary>
/// The client portal: one page of tiles over the account menu's pages, and the approvals an account's portal administrator
/// decides.
/// </summary>
[Authorize]
public sealed class PsaPortalController : Controller
{
    private readonly PsaPortalAccess _access;
    private readonly ITicketService _tickets;
    private readonly PsaPortalOptions _options;
    private readonly INavigationManager _navigationManager;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public PsaPortalController(
        PsaPortalAccess access,
        ITicketService tickets,
        IOptions<PsaPortalOptions> options,
        INavigationManager navigationManager,
        INotifier notifier,
        IHtmlLocalizer<PsaPortalController> htmlLocalizer,
        IStringLocalizer<PsaPortalController> stringLocalizer)
    {
        _access = access;
        _tickets = tickets;
        _options = options.Value;
        _navigationManager = navigationManager;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// The portal page: the sections the user may open, in order.
    /// </summary>
    /// <returns>The page.</returns>
    [HttpGet("portal", Name = "PsaPortal")]
    public async Task<IActionResult> Index()
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);

        if (viewer is null)
        {
            return Forbid();
        }

        return View(new PsaPortalViewModel
        {
            Viewer = viewer,
            Tiles = _options.CreateTiles(await _navigationManager.BuildMenuAsync(UsersConstants.Account.MenuName, ControllerContext), viewer.IsAdministrator),
            WaitingApprovals = viewer.IsAdministrator ? (await _access.ListApprovalsAsync(viewer, HttpContext.RequestAborted)).Count : 0,
        });
    }

    /// <summary>
    /// The requests of the user's account waiting for their approval.
    /// </summary>
    /// <returns>The page.</returns>
    [HttpGet("portal/approvals", Name = "PsaPortalApprovals")]
    public async Task<IActionResult> Approvals()
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);

        if (viewer is not { IsAdministrator: true })
        {
            return Forbid();
        }

        var tickets = await _access.ListApprovalsAsync(viewer, HttpContext.RequestAborted);

        return View(new PsaPortalApprovalsViewModel
        {
            AccountName = viewer.AccountName,
            Requests = [.. tickets.Select(ticket =>
            {
                var part = ticket.GetOrCreate<TicketPart>();

                return new PsaPortalApprovalItem(ticket.ContentItemId, part.Number, ticket.DisplayText, part.RequesterContact?.Name ?? part.RequesterContact?.Email, part.Approval?.Current?.Name, ticket.CreatedUtc);
            })],
        });
    }

    /// <summary>
    /// Approves or refuses a request of the user's account waiting for them.
    /// </summary>
    /// <param name="id">The request.</param>
    /// <param name="approve">Whether to approve it.</param>
    /// <param name="comment">Why, required to refuse.</param>
    /// <returns>A redirect to the approvals.</returns>
    [HttpPost("portal/approvals/{id}", Name = "PsaPortalDecide")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(PsaPortalConstants.RateLimitGroup)]
    public async Task<IActionResult> Decide(string id, bool approve, string comment)
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);
        var ticket = await _tickets.GetAsync(id);

        // Only a request of the viewer's own account that waits for the viewer; anything else is not there for them.
        if (viewer is not { IsAdministrator: true } || !PsaPortalAccess.IsWaitingFor(ticket, viewer))
        {
            return NotFound();
        }

        var result = await _tickets.DecideApprovalAsync(id, viewer.UserId, viewer.UserName, approve, comment, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(approve ? H["The request was approved."] : H["The request was refused; the requester reads why."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);
        }

        return RedirectToRoute("PsaPortalApprovals");
    }
}

/// <summary>
/// The portal page.
/// </summary>
public class PsaPortalViewModel
{
    public PsaPortalViewer Viewer { get; set; }

    public IReadOnlyList<PsaPortalTile> Tiles { get; set; } = [];

    public int WaitingApprovals { get; set; }
}

/// <summary>
/// The approvals page.
/// </summary>
public class PsaPortalApprovalsViewModel
{
    public string AccountName { get; set; }

    public IReadOnlyList<PsaPortalApprovalItem> Requests { get; set; } = [];
}

/// <summary>
/// A request waiting for the portal administrator's approval.
/// </summary>
/// <param name="Id">The request.</param>
/// <param name="Number">Its number.</param>
/// <param name="Subject">Its subject.</param>
/// <param name="RequesterName">Who asked.</param>
/// <param name="StepName">The step waited for.</param>
/// <param name="CreatedUtc">When it was asked, in UTC; shown in the site's time zone.</param>
public sealed record PsaPortalApprovalItem(string Id, string Number, string Subject, string RequesterName, string StepName, DateTime? CreatedUtc);
