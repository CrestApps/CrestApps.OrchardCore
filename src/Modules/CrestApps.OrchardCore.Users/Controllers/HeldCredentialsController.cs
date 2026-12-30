using System.Security.Claims;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Controllers;

/// <summary>
/// Ends the hold on an account's unproved credentials (<see cref="UserCredentialsProof.AreUnprovedCredentialsHeld"/>) at a
/// staff member's word, for an owner who can neither sign in with a code nor reset the password by e-mail. It proves
/// nothing about the address, so nothing is recorded as proved and nothing placed with it, such as guest orders, joins the
/// account.
/// </summary>
[Feature(UsersConstants.Feature.EmailOwnership)]
public sealed class HeldCredentialsController : Controller
{
    private readonly UserManager<IUser> _userManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    public HeldCredentialsController(
        UserManager<IUser> userManager,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<HeldCredentialsController> htmlLocalizer,
        ILogger<HeldCredentialsController> logger)
    {
        _userManager = userManager;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        _logger = logger;
    }

    /// <summary>
    /// Lets the user's password and other sign-ins sign in again.
    /// </summary>
    /// <param name="userId">The user's id.</param>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("users/{userId}/resume-sign-ins", "ResumeHeldSignIns")]
    public async Task<IActionResult> Release(string userId)
    {
        if (await _userManager.FindByIdAsync(userId) is not User account)
        {
            return NotFound();
        }

        if (!await HeldCredentials.CanReleaseAsync(_authorizationService, User, account))
        {
            return Forbid();
        }

        if (UserCredentialsProof.AreUnprovedCredentialsHeld(account))
        {
            UserCredentialsProof.ReleaseUnprovedCredentials(account);

            if ((await _userManager.UpdateAsync(account)).Succeeded)
            {
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("The user '{StaffUserId}' let the password and other sign-ins of the account '{UserId}' sign in again without its email address being confirmed.", User.FindFirstValue(ClaimTypes.NameIdentifier), account.UserId);
                }

                await _notifier.SuccessAsync(H["This user can sign in again."]);
            }
            else
            {
                await _notifier.ErrorAsync(H["The user's sign-ins couldn't be resumed. Try again."]);
            }
        }

        return RedirectToAction("Edit", "Admin", new { area = "OrchardCore.Users", id = account.UserId });
    }
}
