using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Learning.Commerce.Controllers;

/// <summary>
/// The seats an account bought: an admin of the account gives them to members, invites people to them, takes them back
/// and sees the progress of the people holding them, and nobody else's. <see cref="LearningSeatsPortal"/> decides whose
/// account and seats they are, as it does for the seat AI tools.
/// </summary>
[Authorize]
public sealed class LearningSeatsController : Controller
{
    private readonly ILicensePoolService _pools;
    private readonly LearningSeatsPortal _portal;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public LearningSeatsController(ILicensePoolService pools, LearningSeatsPortal portal, INotifier notifier, IHtmlLocalizer<LearningSeatsController> htmlLocalizer)
    {
        _pools = pools;
        _portal = portal;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [HttpGet("account/learning-seats", Name = "LearningSeats")]
    public async Task<IActionResult> Index()
    {
        var account = await _portal.FindAdminAccountAsync(User, HttpContext.RequestAborted);

        if (account is null)
        {
            return Forbid();
        }

        return View(await _portal.BuildAsync(account, HttpContext.RequestAborted));
    }

    [HttpPost("account/learning-seats/{poolId}/give")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Give(string poolId, string userId)
    {
        if (await _portal.FindOwnPoolAsync(User, poolId, HttpContext.RequestAborted) is null)
        {
            return Forbid();
        }

        var result = await _pools.GiveAsync(poolId, userId, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The seat has been given."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost("account/learning-seats/{poolId}/invite")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(string poolId, string email)
    {
        if (await _portal.FindOwnPoolAsync(User, poolId, HttpContext.RequestAborted) is null)
        {
            return Forbid();
        }

        var result = await _pools.InviteAsync(poolId, email, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result, result.Seat?.State == LicenseSeatState.Assigned ? H["{0} is already a member and has the seat.", email ?? string.Empty] : H["{0} is invited. The seat is held until they accept.", email ?? string.Empty]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost("account/learning-seats/seats/{seatId}/remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string seatId, string poolId)
    {
        // The form names the pool; the seat must be one of that pool of the person's account.
        if (string.IsNullOrEmpty(poolId) || await _portal.FindOwnSeatAsync(User, poolId, seatId, HttpContext.RequestAborted) is null)
        {
            return Forbid();
        }

        var result = await _pools.RemoveAsync(seatId, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The seat has been taken back and is free again."]);

        return RedirectToAction(nameof(Index));
    }

    private async Task NotifyAsync(LicenseSeatResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", result.Error ?? string.Empty]);
        }
    }
}
