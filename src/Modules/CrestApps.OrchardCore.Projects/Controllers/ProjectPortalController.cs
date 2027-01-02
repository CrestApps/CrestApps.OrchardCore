using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The projects of the customer's accounts in the client portal: status, dates, milestones and change orders, which an
/// account's administrators approve or reject. Another account's project is not found.
/// </summary>
[Authorize]
[Feature(ProjectsConstants.Features.Portal)]
public sealed class ProjectPortalController : Controller
{
    /// <summary>
    /// The route of the list.
    /// </summary>
    public const string RouteName = "ProjectsPortal";

    /// <summary>
    /// The rate-limit group of change order decisions, held per signed-in user by <see cref="PortalRateLimitsStartup"/>.
    /// </summary>
    internal const string DecisionRateLimitGroup = "projects-portal-change-order-decisions";

    /// <summary>
    /// The change order decisions one user may post in ten minutes: an account administrator decides a few, so a flood
    /// of posts is held before any project work.
    /// </summary>
    internal const int DecisionsPerTenMinutes = 30;

    private readonly ProjectPortalService _portal;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectPortalController"/> class.
    /// </summary>
    public ProjectPortalController(ProjectPortalService portal, INotifier notifier, IHtmlLocalizer<ProjectPortalController> htmlLocalizer)
    {
        _portal = portal;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the projects of the user's accounts.
    /// </summary>
    [HttpGet("account/projects", Name = RouteName)]
    public async Task<IActionResult> Index()
        => View(await _portal.GetProjectsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted));

    /// <summary>
    /// Shows one project with its milestones and change orders.
    /// </summary>
    [HttpGet("account/projects/{projectId}")]
    public async Task<IActionResult> Show(string projectId)
        => await _portal.FindAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), projectId, HttpContext.RequestAborted) is { } project
            ? View(project)
            : NotFound();

    /// <summary>
    /// Approves or rejects a change order waiting for approval.
    /// </summary>
    [HttpPost("account/projects/{projectId}/change-orders/{changeOrderId}")]
    [RateLimitGroup(DecisionRateLimitGroup)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(string projectId, string changeOrderId, bool approve, string note)
    {
        var result = await _portal.DecideAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name, projectId, changeOrderId, approve, note, HttpContext.RequestAborted);

        if (result is null)
        {
            return NotFound();
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(approve ? H["The change order was approved."] : H["The change order was rejected."]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return RedirectToAction(nameof(Show), new { projectId });
    }
}
