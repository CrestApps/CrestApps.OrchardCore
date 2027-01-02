using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Filters;

/// <summary>
/// Tells the people who manage the rules, on the admin dashboard, that rules wait for a lawyer's review or that a review
/// runs out soon. Without one, automated calls and texts to that place are refused.
/// </summary>
internal sealed class OutboundReviewNoticeFilter : IAsyncResultFilter
{
    private const int WarningDays = 30;

    private readonly OutboundRuleCatalog _catalog;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly LinkGenerator _linkGenerator;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundReviewNoticeFilter"/> class.
    /// </summary>
    /// <param name="catalog">The rules.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public OutboundReviewNoticeFilter(
        OutboundRuleCatalog catalog,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IClock clock,
        LinkGenerator linkGenerator,
        IHtmlLocalizer<OutboundReviewNoticeFilter> htmlLocalizer)
    {
        _catalog = catalog;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _clock = clock;
        _linkGenerator = linkGenerator;
        H = htmlLocalizer;
    }

    /// <inheritdoc/>
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (context.Result is ViewResult &&
            IsDashboard(context.ActionDescriptor as ControllerActionDescriptor) &&
            await _authorizationService.AuthorizeAsync(context.HttpContext.User, OutboundRulesPermissions.ManageOutboundRules))
        {
            await WarnAsync(context);
        }

        await next();
    }

    private async Task WarnAsync(ResultExecutingContext context)
    {
        var entries = await _catalog.GetRulesAsync();
        var soon = DateOnly.FromDateTime(_clock.UtcNow).AddDays(WarningDays);
        var open = entries.Count(entry => entry.Status != OutboundReviewStatus.Reviewed);
        var due = entries.Count(entry => entry.Status == OutboundReviewStatus.Reviewed && entry.ReviewDue <= soon);

        if (open == 0 && due == 0)
        {
            return;
        }

        var url = _linkGenerator.GetPathByAction(context.HttpContext, "Index", "OutboundRules", new { area = OutboundRulesConstants.FeatureId });

        if (open > 0)
        {
            await _notifier.WarningAsync(H.Plural(
                open,
                "1 calling rule waits for a lawyer's review. Until then, automated marketing calls and texts to that place are refused. <a href=\"{1}\" class=\"alert-link\">See the rules</a>",
                "{0} calling rules wait for a lawyer's review. Until then, automated marketing calls and texts to those places are refused. <a href=\"{1}\" class=\"alert-link\">See the rules</a>",
                url));
        }

        if (due > 0)
        {
            await _notifier.WarningAsync(H.Plural(
                due,
                "The review of 1 calling rule ends within {2} days. Then automated calls and texts to that place are refused. <a href=\"{1}\" class=\"alert-link\">See the rules</a>",
                "The review of {0} calling rules ends within {2} days. Then automated calls and texts to those places are refused. <a href=\"{1}\" class=\"alert-link\">See the rules</a>",
                url,
                WarningDays));
        }
    }

    private static bool IsDashboard(ControllerActionDescriptor action)
        => action is { ActionName: "Index" } &&
            action.RouteValues.TryGetValue("area", out var area) &&
            ((area == "OrchardCore.Admin" && action.ControllerName == "Admin") ||
                (area == "OrchardCore.AdminDashboard" && action.ControllerName == "Dashboard"));
}
