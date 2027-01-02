using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// The administration report for durable subscription agreements, and the actions an operator can take on
/// one.
/// </summary>
/// <remarks>
/// Every action here goes through the lifecycle service rather than writing the record directly. That is
/// what keeps an operator cancelling in the admin from racing a webhook or the nightly sweep, and what
/// guarantees the change is written to the agreement's audit trail.
/// </remarks>
[Admin("subscription-agreements/{action}/{itemId?}", "SubscriptionAgreements{action}")]
public sealed class SubscriptionAgreementsController : Controller
{
    private const string _optionsStatus = "Options.Status";
    private const string _optionsSearch = "Options.Search";

    private readonly ISubscriptionManager _subscriptionManager;
    private readonly ISubscriptionLifecycleService _lifecycleService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly SubscriptionDisplayText _displayText;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionAgreementsController"/> class.
    /// </summary>
    /// <param name="subscriptionManager">The subscription manager.</param>
    /// <param name="lifecycleService">The service that owns every subscription transition.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier used to surface outcomes.</param>
    /// <param name="displayText">The labels for stored statuses.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionAgreementsController(
        ISubscriptionManager subscriptionManager,
        ISubscriptionLifecycleService lifecycleService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        SubscriptionDisplayText displayText,
        IHtmlLocalizer<SubscriptionAgreementsController> htmlLocalizer,
        IStringLocalizer<SubscriptionAgreementsController> stringLocalizer)
    {
        _subscriptionManager = subscriptionManager;
        _lifecycleService = lifecycleService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _displayText = displayText;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Displays the agreements report.
    /// </summary>
    /// <param name="options">The filter options.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("subscription-agreements", "SubscriptionAgreementsIndex")]
    public async Task<IActionResult> Index(
        SubscriptionAgreementsIndexOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        var result = await _subscriptionManager.PageAsync(pager.Page, pager.PageSize, new SubscriptionQuery
        {
            Status = options.Status,
            Search = options.Search,
        });

        var routeData = new RouteData();

        if (options.Status.HasValue)
        {
            routeData.Values.TryAdd(_optionsStatus, options.Status.Value);
        }

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd(_optionsSearch, options.Search);
        }

        options.Statuses = BuildStatusItems(options.Status);

        // The status filter renders at the end of the list's toolbar.
        var filters = await shapeFactory.CreateAsync("SubscriptionAgreementsListFilters", Arguments.From(new
        {
            Options = options,
        }));

        return View(new SubscriptionAgreementsIndexViewModel
        {
            Options = options,
            List = new AdminListContext<SubscriptionAgreement>
            {
                Source = result.Entries.Select(subscription => new SubscriptionAgreement(subscription)).ToArray(),
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, result.Count, routeData),
            },
        });
    }

    /// <summary>
    /// Preserves the report filter when the toolbar is submitted.
    /// </summary>
    /// <param name="options">The filter options.</param>
    /// <param name="pagerParameters">The page size to keep while filtering.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("subscription-agreements", "SubscriptionAgreementsIndex")]
    public async Task<IActionResult> IndexFilterPost(SubscriptionAgreementsIndexOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var routeValues = new RouteValueDictionary();

        if (options.Status.HasValue)
        {
            routeValues.TryAdd(_optionsStatus, options.Status.Value);
        }

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeValues.TryAdd(_optionsSearch, options.Search);
        }

        if (pagerParameters.PageSize.HasValue)
        {
            routeValues.TryAdd("pageSize", pagerParameters.PageSize.Value);
        }

        return RedirectToAction(nameof(Index), routeValues);
    }

    /// <summary>
    /// Displays one agreement and its history.
    /// </summary>
    /// <param name="itemId">The subscription identifier.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    /// <param name="clock">The clock.</param>
    public async Task<IActionResult> Detail(
        string itemId,
        [FromServices] ICheckoutPaymentProviderResolver providerResolver,
        [FromServices] IClock clock,
        [FromServices] IDisplayManager<SubscriptionAgreement> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var subscription = string.IsNullOrEmpty(itemId) ? null : await _subscriptionManager.FindByIdAsync(itemId);

        if (subscription is null)
        {
            return NotFound();
        }

        return View(new SubscriptionAgreementViewModel
        {
            Subscription = subscription,
            OwnerName = await ResolveOwnerNameAsync(subscription.OwnerId),
            CanResume = SubscriptionTransitionRules.CanResume(subscription, providerResolver, clock.UtcNow),
            Additions = await displayManager.BuildDisplayAsync(new SubscriptionAgreement(subscription), updateModelAccessor.ModelUpdater, SubscriptionConstants.AgreementDetailDisplayType),
        });
    }

    /// <summary>
    /// Ends an agreement.
    /// </summary>
    /// <param name="itemId">The subscription identifier.</param>
    /// <param name="atPeriodEnd">Whether access runs to the end of the paid period.</param>
    /// <param name="reason">The reason recorded.</param>
    [HttpPost]
    public async Task<IActionResult> Cancel(string itemId, bool atPeriodEnd, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var subscription = string.IsNullOrEmpty(itemId) ? null : await _subscriptionManager.FindByIdAsync(itemId);

        if (subscription is null)
        {
            return NotFound();
        }

        // Read before the call: the service changes this same record.
        var before = (subscription.Status, subscription.CancelAtPeriodEnd);

        var changed = await _lifecycleService.CancelAsync(
            itemId,
            atPeriodEnd,
            string.IsNullOrWhiteSpace(reason) ? S["Canceled by an administrator."].Value : reason.Trim(),
            User.FindFirstValue(ClaimTypes.NameIdentifier));

        if (changed is not { Status: SubscriptionStatus.Canceled } || (changed.Status, changed.CancelAtPeriodEnd) == before)
        {
            await _notifier.WarningAsync(H["The subscription was not canceled: it has already ended, or something else was changing it. Check its status and try again if you need to."]);
        }
        else
        {
            // One with no paid period to run to, such as a paused one, ends at once whatever was asked.
            await _notifier.SuccessAsync(changed.CancelAtPeriodEnd
                ? H["The subscription will end when the paid period does."]
                : H["The subscription was canceled."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    /// <summary>
    /// Suspends billing without ending an agreement.
    /// </summary>
    /// <param name="itemId">The subscription identifier.</param>
    /// <param name="reason">The reason recorded.</param>
    [HttpPost]
    public async Task<IActionResult> Pause(string itemId, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var subscription = string.IsNullOrEmpty(itemId) ? null : await _subscriptionManager.FindByIdAsync(itemId);

        if (subscription is null)
        {
            return NotFound();
        }

        // One waiting for its first payment bills nothing to suspend, and a paused one is what Resume starts.
        if (subscription.Status == SubscriptionStatus.Incomplete)
        {
            await _notifier.WarningAsync(H["This subscription is waiting for its first payment. It becomes active when the payment arrives."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        // Read before the call: the service changes this same record.
        var before = subscription.Status;
        var changed = await _lifecycleService.PauseAsync(itemId, string.IsNullOrWhiteSpace(reason) ? S["Paused by an administrator."].Value : reason.Trim());

        if (before != SubscriptionStatus.Paused && changed?.Status == SubscriptionStatus.Paused)
        {
            await _notifier.SuccessAsync(H["Billing was suspended."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Billing was not suspended: the subscription is paused already, has ended, or something else was changing it. Check its status and try again if you need to."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    /// <summary>
    /// Returns a paused, past-due or restorable expired agreement to active, or to its trial while that runs.
    /// </summary>
    /// <param name="itemId">The subscription identifier.</param>
    [HttpPost]
    public async Task<IActionResult> Resume(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        var subscription = string.IsNullOrEmpty(itemId) ? null : await _subscriptionManager.FindByIdAsync(itemId);

        if (subscription is null)
        {
            return NotFound();
        }

        // One bought with a promise to pay becomes active when its first payment arrives, which grants the plan's roles;
        // only that payment starts it, never this button, whatever a request posts.
        if (subscription.Status == SubscriptionStatus.Incomplete)
        {
            await _notifier.WarningAsync(H["This subscription is waiting for its first payment. It becomes active when the payment arrives."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        // Read before the call: the service changes this same record.
        var before = subscription.Status;
        var changed = await _lifecycleService.ResumeAsync(itemId);

        if (changed is null || changed.Status == before || changed.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing))
        {
            await _notifier.WarningAsync(H["The subscription was not resumed: it is active already, has ended, or something else was changing it. Check its status and try again if you need to."]);
        }
        else
        {
            await _notifier.SuccessAsync(changed.Status == SubscriptionStatus.Trialing
                ? H["The subscription is in its trial again."]
                : H["The subscription is active again."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    private List<SelectListItem> BuildStatusItems(SubscriptionStatus? selected)
    {
        var items = new List<SelectListItem>
        {
            new() { Text = S["Any status"], Value = string.Empty, Selected = !selected.HasValue },
        };

        foreach (var status in Enum.GetValues<SubscriptionStatus>())
        {
            items.Add(new SelectListItem
            {
                Text = _displayText.StatusName(status),
                Value = status.ToString(),
                Selected = selected == status,
            });
        }

        return items;
    }

    // The owner is stored by user identifier, which means nothing to the operator reading the page.
    private Task<string> ResolveOwnerNameAsync(string ownerId)
        => SubscriptionOwnerNames.ResolveAsync(HttpContext.RequestServices, ownerId);
}
