using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <summary>
/// The page of a child tenant where its invited first administrator sets a password.
/// </summary>
[AllowAnonymous]
[Feature(TenantHierarchyConstants.Features.Child)]
public sealed class SiteAdministratorController : Controller
{
    private readonly SiteAdministratorInvitations _invitations;
    private readonly ITenantHierarchyBroker _broker;
    private readonly SignInManager<IUser> _signInManager;
    private readonly ISiteService _siteService;
    private readonly AdminOptions _adminOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteAdministratorController"/> class.
    /// </summary>
    /// <param name="invitations">The invitations of this site.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="adminOptions">The admin options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteAdministratorController(
        SiteAdministratorInvitations invitations,
        ITenantHierarchyBroker broker,
        SignInManager<IUser> signInManager,
        ISiteService siteService,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<SiteAdministratorController> stringLocalizer)
    {
        _invitations = invitations;
        _broker = broker;
        _signInManager = signInManager;
        _siteService = siteService;
        _adminOptions = adminOptions.Value;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the form, or that the link doesn't work. Opening it uses nothing up, because mail programs open links too.
    /// </summary>
    /// <param name="token">The token of the link.</param>
    [HttpGet(TenantHierarchyConstants.Routes.SiteAdministrator, Name = "SiteAdministratorInvitation")]
    [RateLimitGroup(TenantHierarchyRateLimitGroups.SiteAdministrator)]
    public async Task<IActionResult> Index(string token)
        => await ShowAsync(token, new SiteAdministratorViewModel(), (await _invitations.FindAsync(token))?.UserName);

    /// <summary>
    /// Sets the password and signs the administrator in.
    /// </summary>
    /// <param name="token">The token of the link.</param>
    /// <param name="model">The password.</param>
    [HttpPost(TenantHierarchyConstants.Routes.SiteAdministrator, Name = "SiteAdministratorAccept")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(TenantHierarchyRateLimitGroups.SiteAdministrator)]
    public async Task<IActionResult> Accept(string token, SiteAdministratorViewModel model)
    {
        if (!string.Equals(model.Password, model.PasswordConfirmation, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.PasswordConfirmation), S["The two passwords are not the same."]);

            return await ShowAsync(token, model, (await _invitations.FindAsync(token))?.UserName);
        }

        var acceptance = await _invitations.AcceptAsync(token, model.Password);

        if (!acceptance.Succeeded)
        {
            foreach (var error in acceptance.Errors)
            {
                ModelState.AddModelError(nameof(model.Password), error);
            }

            return await ShowAsync(token, model, acceptance.User?.UserName);
        }

        await _broker.ReportAdministratorAcceptedAsync(acceptance.User.UserId, HttpContext.RequestAborted);
        await _signInManager.SignInAsync(acceptance.User, isPersistent: false);

        return Redirect($"~/{_adminOptions.AdminUrlPrefix}");
    }

    private async Task<IActionResult> ShowAsync(string token, SiteAdministratorViewModel model, string userName)
    {
        // The link is a secret: no other site, cache or search engine may see it.
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Robots-Tag"] = "noindex";

        model.Token = token;
        model.UserName = userName;
        model.SiteName = (await _siteService.GetSiteSettingsAsync()).SiteName;

        if (userName is null)
        {
            ModelState.Clear();
            Response.StatusCode = StatusCodes.Status404NotFound;
        }

        return View(nameof(Index), model);
    }
}
