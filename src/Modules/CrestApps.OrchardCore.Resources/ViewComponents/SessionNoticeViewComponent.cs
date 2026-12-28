using System.Security.Claims;
using CrestApps.OrchardCore.Resources.Controllers;
using CrestApps.OrchardCore.Resources.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// Renders what a page needs to tell the person that their session ended: the <c>crestapps-session</c> script and the
/// texts of its notice. Every part of a page that asks the server for something on its own renders it, and it is
/// written once.
/// </summary>
public sealed class SessionNoticeViewComponent : ViewComponent
{
    private static readonly object _renderedKey = new();

    private readonly IOptionsMonitor<CookieAuthenticationOptions> _cookieOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionNoticeViewComponent"/> class.
    /// </summary>
    /// <param name="cookieOptions">The sign-in cookie's options, which know the sign-in page.</param>
    public SessionNoticeViewComponent(IOptionsMonitor<CookieAuthenticationOptions> cookieOptions)
    {
        _cookieOptions = cookieOptions;
    }

    /// <summary>
    /// Renders the notice, once on a page and only for a signed-in person.
    /// </summary>
    /// <returns>The rendered notice, or nothing.</returns>
    public IViewComponentResult Invoke()
    {
        if (HttpContext.User.Identity?.IsAuthenticated != true || !HttpContext.Items.TryAdd(_renderedKey, true))
        {
            return Content(string.Empty);
        }

        var options = _cookieOptions.Get(IdentityConstants.ApplicationScheme);
        var returnUrl = Url.Action(nameof(SessionController.SignedIn), "Session", new { area = "CrestApps.OrchardCore.Resources" });

        return View(new SessionNoticeViewModel
        {
            UserId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier),
            StateUrl = Url.RouteUrl(SessionEndpoints.StateRouteName),
            ActivityUrl = Url.RouteUrl(SessionEndpoints.ActivityRouteName),
            SignInUrl = HttpContext.Request.PathBase + options.LoginPath + QueryString.Create(options.ReturnUrlParameter, returnUrl ?? "/"),
        });
    }
}
