using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Controllers;

/// <summary>
/// The inbound email quarantine: the emails held back with their cause (a sender over an address's throttle, automatic
/// mail the service desk does not answer), with a way to release each one (it is received as if it had just arrived) or
/// to dismiss it.
/// </summary>
[Admin("omnichannel/email/quarantine/{action}", "EmailQuarantine{action}")]
public sealed class QuarantineController : Controller
{
    private readonly IEmailQuarantine _quarantine;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuarantineController"/> class.
    /// </summary>
    /// <param name="quarantine">The quarantine.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public QuarantineController(
        IEmailQuarantine quarantine,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<QuarantineController> htmlLocalizer,
        IStringLocalizer<QuarantineController> stringLocalizer)
    {
        _quarantine = quarantine;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the quarantined emails.
    /// </summary>
    /// <param name="q">Part of a sender or a subject.</param>
    /// <param name="status">The status to show; empty shows the held emails.</param>
    /// <param name="cause">The cause to show; empty shows every cause.</param>
    /// <param name="pagerParameters">The page to show and its size.</param>
    /// <param name="pagerOptions">The site's pager settings.</param>
    /// <param name="shapeFactory">The shape factory, for the pager and the filters.</param>
    /// <returns>The list.</returns>
    public async Task<IActionResult> Index(
        string q,
        string status,
        string cause,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return Forbid();
        }

        // The held emails are the ones waiting for a person, so they are shown unless another status is asked for.
        EmailQuarantineStatus? statusFilter = string.Equals(status, "all", StringComparison.OrdinalIgnoreCase)
            ? null
            : Enum.TryParse<EmailQuarantineStatus>(status, ignoreCase: true, out var parsed) ? parsed : EmailQuarantineStatus.Held;

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (items, total) = await _quarantine.PageAsync(
            new EmailQuarantineQuery { Search = q, Status = statusFilter, Cause = string.IsNullOrWhiteSpace(cause) ? null : cause.Trim() },
            pager.Page,
            pager.PageSize,
            HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            routeData.Values.TryAdd("status", status);
        }

        if (!string.IsNullOrWhiteSpace(cause))
        {
            routeData.Values.TryAdd("cause", cause);
        }

        var model = new EmailQuarantineListViewModel
        {
            Search = q,
            TotalCount = total,
            List = new AdminListContext<EmailQuarantineItem>
            {
                Source = items,
                Pager = await shapeFactory.PagerAsync(pager, total, routeData),
            },
        };

        model.List.ToolbarActions = await shapeFactory.CreateAdminListFiltersAsync(
            "EmailQuarantine",
            "email-quarantine-filter",
            new AdminListFilter("status",
            [
                new SelectListItem(S["Held"], nameof(EmailQuarantineStatus.Held), statusFilter == EmailQuarantineStatus.Held),
                new SelectListItem(S["Released"], nameof(EmailQuarantineStatus.Released), statusFilter == EmailQuarantineStatus.Released),
                new SelectListItem(S["Dismissed"], nameof(EmailQuarantineStatus.Dismissed), statusFilter == EmailQuarantineStatus.Dismissed),
                new SelectListItem(S["Every status"], "all", statusFilter is null),
            ], S["Filter by status"], S["Status"]),
            new AdminListFilter("cause",
            [
                new SelectListItem(S["Every cause"], string.Empty, string.IsNullOrWhiteSpace(cause)),
                new SelectListItem(S["Sender over the limit"], EmailQuarantineCauses.SenderThrottled, string.Equals(cause, EmailQuarantineCauses.SenderThrottled, StringComparison.Ordinal)),
                new SelectListItem(S["Automatic mail"], EmailQuarantineCauses.AutomaticMail, string.Equals(cause, EmailQuarantineCauses.AutomaticMail, StringComparison.Ordinal)),
                new SelectListItem(S["Refused"], EmailQuarantineCauses.Refused, string.Equals(cause, EmailQuarantineCauses.Refused, StringComparison.Ordinal)),
            ], S["Filter by cause"], S["Cause"]));

        return View(model);
    }

    /// <summary>
    /// Releases a held email: it is received as if it had just arrived.
    /// </summary>
    /// <param name="id">The quarantined email.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    /// <returns>A redirect.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return Forbid();
        }

        if (await _quarantine.ReleaseAsync(id, User.Identity?.Name, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The email was released and received."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The email could not be released: it is no longer held, or the feature that held it is off."]);
        }

        return Back(returnUrl);
    }

    /// <summary>
    /// Dismisses a held email: it is never received.
    /// </summary>
    /// <param name="id">The quarantined email.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    /// <returns>A redirect.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Dismiss(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return Forbid();
        }

        if (await _quarantine.DismissAsync(id, User.Identity?.Name, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The email was dismissed."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The email is no longer held."]);
        }

        return Back(returnUrl);
    }

    private IActionResult Back(string returnUrl)
        => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? this.LocalRedirect(returnUrl, true)
            : RedirectToAction(nameof(Index));
}
