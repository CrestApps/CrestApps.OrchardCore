using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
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

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Controllers;

/// <summary>
/// The client portal: one page of tiles over the account menu's pages, and the approvals an account's portal administrator
/// decides.
/// </summary>
[Authorize]
public sealed class ProfessionalServicesPortalController : Controller
{
    private readonly ProfessionalServicesPortalAccess _access;
    private readonly ITicketService _tickets;
    private readonly ProfessionalServicesPortalOptions _options;
    private readonly INavigationManager _navigationManager;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ProfessionalServicesPortalController(
        ProfessionalServicesPortalAccess access,
        ITicketService tickets,
        IOptions<ProfessionalServicesPortalOptions> options,
        INavigationManager navigationManager,
        INotifier notifier,
        IHtmlLocalizer<ProfessionalServicesPortalController> htmlLocalizer,
        IStringLocalizer<ProfessionalServicesPortalController> stringLocalizer)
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
    [HttpGet("portal", Name = "ProfessionalServicesPortal")]
    public async Task<IActionResult> Index()
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);

        if (viewer is null)
        {
            return Forbid();
        }

        return View(new ProfessionalServicesPortalViewModel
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
    [HttpGet("portal/approvals", Name = "ProfessionalServicesPortalApprovals")]
    public async Task<IActionResult> Approvals()
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);

        if (viewer is not { IsAdministrator: true })
        {
            return Forbid();
        }

        var tickets = await _access.ListApprovalsAsync(viewer, HttpContext.RequestAborted);

        return View(new ProfessionalServicesPortalApprovalsViewModel
        {
            AccountName = viewer.AccountName,
            Requests = [.. tickets.Select(ticket =>
            {
                var part = ticket.GetOrCreate<TicketPart>();

                return new ProfessionalServicesPortalApprovalItem(ticket.ContentItemId, part.Number, ticket.DisplayText, part.RequesterContact?.Name ?? part.RequesterContact?.Email, part.Approval?.Current?.Name, ticket.CreatedUtc);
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
    [HttpPost("portal/approvals/{id}", Name = "ProfessionalServicesPortalDecide")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(ProfessionalServicesPortalConstants.RateLimitGroup)]
    public async Task<IActionResult> Decide(string id, bool approve, string comment)
    {
        var viewer = await _access.GetViewerAsync(User, HttpContext.RequestAborted);
        var ticket = await _tickets.GetAsync(id);

        // Only a request of the viewer's own account that waits for the viewer; anything else is not there for them.
        if (viewer is not { IsAdministrator: true } || !ProfessionalServicesPortalAccess.IsWaitingFor(ticket, viewer))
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

        return RedirectToRoute("ProfessionalServicesPortalApprovals");
    }
}

/// <summary>
/// The portal page.
/// </summary>
public class ProfessionalServicesPortalViewModel
{
    public ProfessionalServicesPortalViewer Viewer { get; set; }

    public IReadOnlyList<ProfessionalServicesPortalTile> Tiles { get; set; } = [];

    public int WaitingApprovals { get; set; }
}

/// <summary>
/// The approvals page.
/// </summary>
public class ProfessionalServicesPortalApprovalsViewModel
{
    public string AccountName { get; set; }

    public IReadOnlyList<ProfessionalServicesPortalApprovalItem> Requests { get; set; } = [];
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
public sealed record ProfessionalServicesPortalApprovalItem(string Id, string Number, string Subject, string RequesterName, string StepName, DateTime? CreatedUtc);
