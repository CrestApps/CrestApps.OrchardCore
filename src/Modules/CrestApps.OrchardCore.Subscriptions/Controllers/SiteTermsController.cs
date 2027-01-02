using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Filters;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// Where a person who has a site accepts the terms at their first sign-in and when a text changed, and reads what they
/// accepted.
/// </summary>
[Authorize]
[Feature(SubscriptionConstants.Features.SiteTerms)]
public sealed class SiteTermsController : Controller
{
    private readonly SoldSiteTerms _terms;
    private readonly SiteTermsForm _form;
    private readonly UserManager<IUser> _userManager;
    private readonly SignInManager<IUser> _signInManager;
    private readonly IShapeFactory _shapeFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteTermsController"/> class.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <param name="form">The box to tick.</param>
    /// <param name="userManager">The users.</param>
    /// <param name="signInManager">Renews the session once nothing is left to accept.</param>
    /// <param name="shapeFactory">Creates the pages, so a theme can replace them.</param>
    public SiteTermsController(
        SoldSiteTerms terms,
        SiteTermsForm form,
        UserManager<IUser> userManager,
        SignInManager<IUser> signInManager,
        IShapeFactory shapeFactory)
    {
        _terms = terms;
        _form = form;
        _userManager = userManager;
        _signInManager = signInManager;
        _shapeFactory = shapeFactory;
    }

    /// <summary>
    /// Shows what is left to accept, or what was accepted.
    /// </summary>
    /// <param name="returnUrl">The page to go to next.</param>
    [HttpGet("site-terms")]
    public async Task<IActionResult> Index(string returnUrl)
    {
        if (await _userManager.GetUserAsync(User) is not User user)
        {
            return Forbid();
        }

        NeverStore();
        Response.Cookies.Append(SiteTermsFilter.AskedCookie, "1", new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/",
        });

        var standings = await _terms.GetStandingsAsync(user.UserId, HttpContext.RequestAborted);
        var outstanding = GetOutstanding(standings);

        if (outstanding.Length == 0)
        {
            await RenewSessionAsync(user);

            return string.IsNullOrEmpty(returnUrl)
                ? View("Accepted", await _shapeFactory.CreateAsync("SiteTermsAcceptedPage", Arguments.From(new { Texts = GetAccepted(standings) })))
                : GoTo(returnUrl);
        }

        return await ShowAsync(returnUrl, outstanding);
    }

    /// <summary>
    /// Records that the person accepts the texts that were shown.
    /// </summary>
    /// <param name="model">The form.</param>
    [HttpPost("site-terms")]
    [RateLimitGroup(SubscriptionConstants.RateLimitGroups.SiteTerms)]
    [ActionName(nameof(Index))]
    public async Task<IActionResult> IndexPost(SiteTermsViewModel model)
    {
        if (await _userManager.GetUserAsync(User) is not User user)
        {
            return Forbid();
        }

        NeverStore();

        var outstanding = GetOutstanding(await _terms.GetStandingsAsync(user.UserId, HttpContext.RequestAborted));

        if (outstanding.Length > 0)
        {
            if (_form.FindError(model, outstanding) is { } error)
            {
                ModelState.Clear();
                ModelState.AddModelError(nameof(model.Accept), error);

                return await ShowAsync(model.ReturnUrl, outstanding);
            }

            var acceptance = await _terms.AcceptAsync(outstanding.Select(standing => standing.Document), user.UserName, user.Email, user.UserId, HttpContext.RequestAborted);

            await _terms.RecordAsync(acceptance, user.UserId, user.UserName, HttpContext.RequestAborted);
        }

        await RenewSessionAsync(user);

        return GoTo(model.ReturnUrl);
    }

    private async Task<IActionResult> ShowAsync(string returnUrl, WaiverStanding[] outstanding)
        => View(nameof(Index), await _shapeFactory.CreateAsync<SiteTermsViewModel>("SiteTermsPage", model =>
        {
            model.ReturnUrl = returnUrl;
            _form.Populate(model, outstanding);
        }));

    private static WaiverStanding[] GetOutstanding(IEnumerable<WaiverStanding> standings)
        => [.. standings.Where(standing => !standing.IsSigned)];

    private static SiteTermsText[] GetAccepted(IEnumerable<WaiverStanding> standings)
        => [.. standings.Select(standing => new SiteTermsText(
            standing.Document.Name,
            standing.Document.GetVersion(standing.Signature.VersionNumber) ?? standing.Document.GetCurrentVersion(),
            standing.Signature.SignedUtc))];

    // The session was marked when its claims were made, and is made again without the mark.
    private async Task RenewSessionAsync(User user)
    {
        if (User.HasClaim(claim => claim.Type == SiteTermsClaimsProvider.TermsDueClaim))
        {
            await _signInManager.RefreshSignInAsync(user);
        }
    }

    private LocalRedirectResult GoTo(string returnUrl)
        => LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"));

    private void NeverStore()
    {
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
    }
}
