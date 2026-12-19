using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.RateLimits;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Approvals.Controllers;

/// <summary>
/// The page an e-mailed Approve or Reject link opens. Opening it decides nothing (mail scanners open links); the
/// approver confirms with a button, and the link is spent once it decided. The link works without signing in, as the
/// approver it was sent to, unless the request's approval type requires a signed-in decision.
/// </summary>
[AllowAnonymous]
public sealed class ApprovalDecisionLinkController : Controller
{
    /// <summary>
    /// The rate-limit group of the decision page, held per visitor address by <see cref="RateLimitsStartup"/>.
    /// </summary>
    internal const string RateLimitGroup = "approvals-decision-links";

    /// <summary>
    /// The decision pages one address may open or post in ten minutes: an approver opens a page and confirms, so a
    /// flood of guessed or replayed links is held before any token or request work.
    /// </summary>
    internal const int RequestsPerTenMinutes = 60;

    private readonly ApprovalDecisionLinks _links;
    private readonly UserManager<IUser> _userManager;
    private readonly IUserClaimsPrincipalFactory<IUser> _principalFactory;

    internal readonly IStringLocalizer S;

    public ApprovalDecisionLinkController(
        ApprovalDecisionLinks links,
        UserManager<IUser> userManager,
        IUserClaimsPrincipalFactory<IUser> principalFactory,
        IStringLocalizer<ApprovalDecisionLinkController> stringLocalizer)
    {
        _links = links;
        _userManager = userManager;
        _principalFactory = principalFactory;
        S = stringLocalizer;
    }

    [HttpGet("approvals/decision/{token}", Name = ApprovalsConstants.DecisionLinkRouteName)]
    [RateLimitGroup(RateLimitGroup)]
    public async Task<IActionResult> Index(string token)
    {
        var (link, request, error) = await _links.OpenAsync(token, HttpContext.RequestAborted);

        if (error is null && _links.RequiresSignIn(request) && User.Identity?.IsAuthenticated != true)
        {
            return Challenge();
        }

        return View(new ApprovalDecisionLinkViewModel
        {
            Token = token,
            Kind = link?.Kind ?? ApprovalDecisionKind.Approve,
            Request = request,
            Message = error,
            RequestUrl = request is null ? null : Url.Content(ApprovalNotificationObserver.RequestUrl(request)),
        });
    }

    [HttpPost("approvals/decision/{token}")]
    [RateLimitGroup(RateLimitGroup)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IndexPost(string token, ApprovalDecisionLinkViewModel model)
    {
        var (link, request, error) = await _links.OpenAsync(token, HttpContext.RequestAborted);
        var viewModel = new ApprovalDecisionLinkViewModel
        {
            Token = token,
            Note = model?.Note,
            Kind = link?.Kind ?? ApprovalDecisionKind.Approve,
            Request = request,
            Message = error,
            RequestUrl = request is null ? null : Url.Content(ApprovalNotificationObserver.RequestUrl(request)),
        };

        if (error is not null)
        {
            return View(nameof(Index), viewModel);
        }

        var approver = await ApproverAsync(link, request);

        if (approver is null)
        {
            if (_links.RequiresSignIn(request) && User.Identity?.IsAuthenticated != true)
            {
                return Challenge();
            }

            viewModel.Message = S["The link was sent to someone else. Sign in as yourself and open the request."];

            return View(nameof(Index), viewModel);
        }

        var result = await _links.DecideAsync(token, approver, model?.Note, HttpContext.RequestAborted);

        viewModel.Request = result.Request ?? request;

        if (!result.Succeeded)
        {
            viewModel.Message = string.Join(" ", result.Errors);

            return View(nameof(Index), viewModel);
        }

        viewModel.Decided = true;
        viewModel.Message = link.Kind == ApprovalDecisionKind.Approve ? S["Thank you. You approved the request."] : S["Thank you. You rejected the request."];

        return View(nameof(Index), viewModel);
    }

    // The approver the link was sent to: the signed-in person when it is them, or the link's approver loaded for this
    // decision when nobody is signed in and the type allows it. A different signed-in person gets nobody.
    private async Task<ClaimsPrincipal> ApproverAsync(ApprovalDecisionLink link, ApprovalRequest request)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return string.Equals(User.FindFirstValue(ClaimTypes.NameIdentifier), link.UserId, StringComparison.Ordinal) ? User : null;
        }

        // A disabled or locked-out account decides nothing, even with a link sent before it was.
        if (_links.RequiresSignIn(request)
            || await _userManager.FindByIdAsync(link.UserId) is not { } user
            || (user is User account && !account.IsEnabled)
            || await _userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        return await _principalFactory.CreateAsync(user);
    }
}
