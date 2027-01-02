using CrestApps.OrchardCore.Subscriptions.Controllers;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using OrchardCore;

namespace CrestApps.OrchardCore.Subscriptions.Filters;

/// <summary>
/// Shows a person who has a site the terms they still have to accept: once after they signed in, on the first page of the
/// site's content they open, and every time they open their sites. Paying, canceling and everything else stays open.
/// </summary>
internal sealed class SiteTermsFilter : IAsyncActionFilter
{
    /// <summary>
    /// The session cookie that says the person was asked.
    /// </summary>
    public const string AskedCookie = "site-terms-asked";

    /// <inheritdoc/>
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.HttpContext.Request;

        if (!HttpMethods.IsGet(request.Method) ||
            !context.HttpContext.User.HasClaim(SiteTermsClaimsProvider.TermsDueClaim, "true") ||
            !(context.Controller is MySitesController || (IsContentPage(context) && !request.Cookies.ContainsKey(AskedCookie))))
        {
            return next();
        }

        context.Result = new RedirectToActionResult(nameof(SiteTermsController.Index), "SiteTerms", new
        {
            area = "CrestApps.OrchardCore.Subscriptions",
            returnUrl = (request.PathBase + request.Path + request.QueryString).ToString(),
        });

        return Task.CompletedTask;
    }

    private static bool IsContentPage(ActionExecutingContext context)
        => context.RouteData.Values.TryGetValue("area", out var area) && string.Equals(area as string, OrchardCoreFeatureIds.Contents, StringComparison.Ordinal) &&
            context.RouteData.Values.TryGetValue("controller", out var controller) && string.Equals(controller as string, "Item", StringComparison.Ordinal);
}
