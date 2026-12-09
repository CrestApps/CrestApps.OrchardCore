using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// The signed-in customer's subscriptions on the storefront account, where they can stop one from renewing
/// (<see cref="CustomerSubscriptionService"/>). The list is the <c>AccountSubscriptions</c> shape, so a theme can
/// override it.
/// </summary>
[Authorize]
public sealed class AccountSubscriptionsController : Controller
{
    private readonly CustomerSubscriptionService _customerSubscriptions;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public AccountSubscriptionsController(
        CustomerSubscriptionService customerSubscriptions,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IClock clock,
        IShapeFactory shapeFactory,
        IStringLocalizer<AccountSubscriptionsController> stringLocalizer,
        IHtmlLocalizer<AccountSubscriptionsController> htmlLocalizer)
    {
        _customerSubscriptions = customerSubscriptions;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _clock = clock;
        _shapeFactory = shapeFactory;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [HttpGet("account/subscriptions", Name = "AccountSubscriptions")]
    public async Task<IActionResult> Index()
    {
        var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(ownerId) || !await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageOwnSubscriptions))
        {
            return Forbid();
        }

        var now = _clock.UtcNow;
        var subscriptions = (await _customerSubscriptions.ListOwnAsync(ownerId, HttpContext.RequestAborted))
            .Select(subscription => new CustomerSubscription(subscription, subscription.IsCurrent(now)))
            .ToArray();

        return View(await _shapeFactory.CreateAsync<AccountSubscriptionsViewModel>("AccountSubscriptions", model =>
        {
            model.Subscriptions = subscriptions;
        }));
    }

    [HttpPost("account/subscriptions/{itemId}/cancel", Name = "AccountSubscriptionCancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(string itemId)
    {
        var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(ownerId) || !await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageOwnSubscriptions))
        {
            return Forbid();
        }

        var subscription = await _customerSubscriptions.FindOwnAsync(ownerId, itemId);

        if (subscription is null)
        {
            return NotFound();
        }

        await _customerSubscriptions.CancelOwnAsync(subscription, atPeriodEnd: true, S["Canceled by the subscriber."].Value, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(H["Your subscription will not renew. You keep access until the end of the period you have paid for."]);

        return RedirectToAction(nameof(Index));
    }
}
