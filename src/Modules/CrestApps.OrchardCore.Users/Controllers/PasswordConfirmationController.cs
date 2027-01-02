using CrestApps.OrchardCore.Users.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OpenIddict.Abstractions;
using OrchardCore.Admin;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users.Controllers;

/// <summary>
/// Asks the signed-in person for their password again before a sensitive page, such as their pay, and returns them to
/// it. It also asks for a chat or a connected application that wants to show them the same information. Failed tries count toward the account's lockout, like a sign-in.
/// </summary>
[Admin]
public sealed class PasswordConfirmationController : Controller
{
    private readonly IPasswordConfirmation _confirmation;
    private readonly IConnectionPasswordConfirmation _connectionConfirmation;
    private readonly UserManager<IUser> _userManager;
    private readonly SignInManager<IUser> _signInManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordConfirmationController"/> class.
    /// </summary>
    /// <param name="confirmation">The password confirmation.</param>
    /// <param name="connectionConfirmation">The password confirmation of chats and connected applications.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager, for the password check and its lockout.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PasswordConfirmationController(
        IPasswordConfirmation confirmation,
        IConnectionPasswordConfirmation connectionConfirmation,
        UserManager<IUser> userManager,
        SignInManager<IUser> signInManager,
        IStringLocalizer<PasswordConfirmationController> stringLocalizer)
    {
        _confirmation = confirmation;
        _connectionConfirmation = connectionConfirmation;
        _userManager = userManager;
        _signInManager = signInManager;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the password box.
    /// </summary>
    /// <param name="returnUrl">The local page to return to.</param>
    /// <param name="connection">The token of the chat or the connected application that asks, when it is not a page.</param>
    /// <returns>The page.</returns>
    [Admin("confirm-password", "UsersPasswordConfirmation")]
    public async Task<IActionResult> Index(string returnUrl, string connection)
    {
        if (await _userManager.GetUserAsync(User) is not { } user)
        {
            return Forbid();
        }

        return View(new PasswordConfirmationViewModel
        {
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null,
            Connection = connection,
            Request = await ReadAsync(connection),
            HasPassword = await _userManager.HasPasswordAsync(user),
            Minutes = (int)_confirmation.Window.TotalMinutes,
        });
    }

    /// <summary>
    /// Checks the password and returns to the page.
    /// </summary>
    /// <param name="model">The password and the page.</param>
    /// <returns>The page, or the password box again.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("confirm-password", "UsersPasswordConfirmation")]
    public async Task<IActionResult> IndexPost(PasswordConfirmationViewModel model)
    {
        if (await _userManager.GetUserAsync(User) is not { } user)
        {
            return Forbid();
        }

        model.ReturnUrl = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : null;
        model.Request = await ReadAsync(model.Connection);
        model.HasPassword = await _userManager.HasPasswordAsync(user);
        model.Minutes = (int)_confirmation.Window.TotalMinutes;

        if (!model.HasPassword || (!string.IsNullOrEmpty(model.Connection) && model.Request is null))
        {
            return View(model);
        }

        if (string.IsNullOrEmpty(model.Password))
        {
            ModelState.AddModelError(nameof(model.Password), S["Enter your password."]);

            return View(model);
        }

        var result = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);

        if (result.Succeeded && !string.IsNullOrEmpty(model.Connection))
        {
            // Only the connection that asked is confirmed. Pages of this browser still ask.
            if (await _connectionConfirmation.ConfirmAsync(User, model.Connection, HttpContext.RequestAborted))
            {
                return RedirectToAction(nameof(Confirmed));
            }

            // The link expired while the password was typed.
            model.Request = null;
            model.Password = null;

            return View(model);
        }

        if (result.Succeeded)
        {
            await _confirmation.ConfirmAsync(User, HttpContext.RequestAborted);

            return string.IsNullOrEmpty(model.ReturnUrl) ? Redirect("~/Admin") : LocalRedirect(model.ReturnUrl);
        }

        ModelState.AddModelError(nameof(model.Password), result.IsLockedOut
            ? S["Too many wrong tries: the account is locked for a while."]
            : S["That isn't your password."]);
        model.Password = null;

        return View(model);
    }

    /// <summary>
    /// Tells the person to go back to the chat or the application that asked.
    /// </summary>
    /// <returns>The page.</returns>
    [Admin("confirm-password/done", "UsersPasswordConfirmed")]
    public IActionResult Confirmed()
    {
        return View((int)_confirmation.Window.TotalMinutes);
    }

    private async Task<PasswordConfirmationRequest> ReadAsync(string connection)
    {
        var request = await _connectionConfirmation.ReadAsync(User, connection, HttpContext.RequestAborted);

        // A person knows an application by its name. Without OpenID there is none to ask.
        if (!string.IsNullOrEmpty(request?.Client)
            && HttpContext.RequestServices.GetService<IOpenIddictApplicationManager>() is { } applications
            && await applications.FindByClientIdAsync(request.Client, HttpContext.RequestAborted) is { } application
            && await applications.GetDisplayNameAsync(application, HttpContext.RequestAborted) is { Length: > 0 } name)
        {
            request.Client = name;
        }

        return request;
    }
}
