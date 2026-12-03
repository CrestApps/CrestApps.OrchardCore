using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.RateLimits;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Customers.Controllers;

/// <summary>
/// The guest-order claim link (see <see cref="GuestOrderClaims"/>): asking for it from the orders page, and the page it
/// opens, which confirms the address and adds the guest orders to the account. Opening the link changes nothing; the
/// page's form does, so a mail scanner that follows links can't use it. Each page's content is a shape
/// (<c>GuestOrderClaim</c>, <c>GuestOrderClaimInvalid</c>) that a theme can override, and both posts are in the
/// <see cref="GuestOrderClaimConstants.RateLimitGroup"/> rate limit group.
/// </summary>
[Authorize]
public sealed class GuestOrderClaimController : Controller
{
    private const string OrdersRouteName = "AccountOrders";

    private readonly GuestOrderClaims _claims;
    private readonly GuestOrderClaimLinks _links;
    private readonly UserManager<IUser> _userManager;
    private readonly IEmailOwnershipConfirmationPage _confirmationPage;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public GuestOrderClaimController(
        GuestOrderClaims claims,
        GuestOrderClaimLinks links,
        UserManager<IUser> userManager,
        IEmailOwnershipConfirmationPage confirmationPage,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IStringLocalizer<GuestOrderClaimController> stringLocalizer,
        IHtmlLocalizer<GuestOrderClaimController> htmlLocalizer)
    {
        _claims = claims;
        _links = links;
        _userManager = userManager;
        _confirmationPage = confirmationPage;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [HttpPost("account/orders/claim", Name = GuestOrderClaimConstants.RequestRouteName)]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(GuestOrderClaimConstants.RateLimitGroup)]
    public async Task<IActionResult> Ask(string returnUrl = null)
    {
        if (await _userManager.GetUserAsync(User) is not User account)
        {
            return Forbid();
        }

        var result = await _links.RequestAsync(account, ClientNetworkKey.NetworkOnly(HttpContext), HttpContext.RequestAborted);

        switch (result)
        {
            case GuestOrderClaimRequestResult.AlreadyConfirmed:
                await _notifier.InformationAsync(H["Your email address is confirmed already, so the orders placed with it as a guest are in your account."]);
                break;

            case GuestOrderClaimRequestResult.TooManyRequests:
                await _notifier.WarningAsync(H["Too many links were asked for. Wait a while and try again."]);
                break;

            case GuestOrderClaimRequestResult.EmailUnavailable:
                await _notifier.WarningAsync(H["This store can't send email right now, so no link was sent."]);
                break;

            default:
                await _notifier.SuccessAsync(H["If orders were placed as a guest with {0}, a link that adds them to your account is on its way there. Open it while you're signed in to this account.", account.Email]);
                break;
        }

        return RedirectToOrders(returnUrl);
    }

    [HttpGet("account/orders/claim/confirm", Name = GuestOrderClaimConstants.ConfirmRouteName)]
    public async Task<IActionResult> Confirm(string token)
    {
        if (await _userManager.GetUserAsync(User) is not User account)
        {
            return Forbid();
        }

        if (!GuestOrderClaims.CanRequest(account))
        {
            await _notifier.InformationAsync(H["Your email address is confirmed already, so the orders placed with it as a guest are in your account."]);

            return RedirectToOrders(null);
        }

        if (!_claims.IsFor(token, account))
        {
            return View("Invalid", await _shapeFactory.CreateAsync("GuestOrderClaimInvalid"));
        }

        return View(await CreateShapeAsync(account, token));
    }

    [HttpPost("account/orders/claim/confirm")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(GuestOrderClaimConstants.RateLimitGroup)]
    public async Task<IActionResult> Confirm(GuestOrderClaimViewModel model)
    {
        if (await _userManager.GetUserAsync(User) is not User account)
        {
            return Forbid();
        }

        var outcome = await _claims.ClaimAsync(account, model.Token, model.Password, HttpContext.RequestAborted);

        switch (outcome.Result)
        {
            case GuestOrderClaimResult.LoginRefused:
                // As in the other proof flows, the login policy's own answer.
                return outcome.LoginRefusal;

            case GuestOrderClaimResult.Claimed:
                // The claim signed this browser in again and raised the sign-in.
                await _notifier.SuccessAsync(H["Your email address is confirmed, and the orders placed with it as a guest are now in your account."]);

                return RedirectToOrders(null);

            case GuestOrderClaimResult.AlreadyConfirmed:
                await _notifier.InformationAsync(H["Your email address is confirmed already, so the orders placed with it as a guest are in your account."]);

                return RedirectToOrders(null);

            case GuestOrderClaimResult.InvalidLink:
                return View("Invalid", await _shapeFactory.CreateAsync("GuestOrderClaimInvalid"));

            case GuestOrderClaimResult.PasswordRequired:
                ModelState.AddModelError(nameof(model.Password), S["Enter your password to confirm."]);
                break;

            case GuestOrderClaimResult.WrongPassword:
                ModelState.AddModelError(nameof(model.Password), S["That password isn't right."]);
                break;

            case GuestOrderClaimResult.Failed:
                ModelState.AddModelError(string.Empty, S["Your confirmation could not be saved, so nothing changed. Try again."]);
                break;
        }

        return View(await CreateShapeAsync(account, model.Token));
    }

    // What the page shows: the address, whether it asks for the password, and what confirming removes, as the "Confirm
    // it's you" page shows it; or, for an account a link can't confirm, that page's address.
    // The page is the GuestOrderClaim shape, so a theme can override it.
    private async Task<IShape> CreateShapeAsync(User account, string token)
    {
        var needsConfirmationPage = GuestOrderClaims.NeedsConfirmationPage(account);
        var confirmationPageUrl = needsConfirmationPage
            ? await _confirmationPage.GetUrlAsync(account, Url.RouteUrl(OrdersRouteName), HttpContext.RequestAborted)
            : null;

        return await _shapeFactory.CreateAsync<GuestOrderClaimViewModel>("GuestOrderClaim", model =>
        {
            model.Token = token;
            model.Email = account.Email;
            model.AsksPassword = GuestOrderClaims.AsksPassword(account);
            model.RemovedLogins = [.. (account.LoginInfos ?? []).Select(login => login.ProviderDisplayName ?? login.LoginProvider).Distinct(StringComparer.Ordinal)];
            model.RemovedPasskeys = account.Passkeys?.Count ?? 0;
            model.NeedsConfirmationPage = needsConfirmationPage;
            model.ConfirmationPageUrl = confirmationPageUrl;
        });
    }

    private RedirectResult RedirectToOrders(string returnUrl)
    {
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return Redirect(Url.RouteUrl(OrdersRouteName) ?? Url.Content("~/"));
    }
}
