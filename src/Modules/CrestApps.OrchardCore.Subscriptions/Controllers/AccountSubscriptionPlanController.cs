using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// Where the signed-in owner of a subscription changes it to another plan, or takes back a change that waits.
/// </summary>
[Authorize]
[RateLimitGroup(SubscriptionConstants.RateLimitGroups.SubscriptionPlanChange)]
public sealed class AccountSubscriptionPlanController : Controller
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly IAuthorizationService _authorizationService;
    private readonly SubscriptionPlanPages _pages;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountSubscriptionPlanController"/> class.
    /// </summary>
    /// <param name="subscriptions">The subscriptions.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="pages">The pages and what they do.</param>
    public AccountSubscriptionPlanController(
        ISubscriptionManager subscriptions,
        IAuthorizationService authorizationService,
        SubscriptionPlanPages pages)
    {
        _subscriptions = subscriptions;
        _authorizationService = authorizationService;
        _pages = pages;
    }

    /// <summary>
    /// Shows the plans the subscription can be changed to.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    [HttpGet("account/subscriptions/{itemId}/plan", Name = SubscriptionRouteNames.AccountSubscriptionPlan)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index(string itemId)
    {
        if (await FindOwnedAsync(itemId) is not { } subscription)
        {
            return NotFound();
        }

        return View(await _pages.CreatePickerAsync(
            subscription,
            isStaff: false,
            offer => Url.RouteUrl(SubscriptionRouteNames.AccountSubscriptionPlanReview, new { itemId, plan = offer.Plan.ContentItemId, price = offer.PriceId }),
            Url.RouteUrl(SubscriptionRouteNames.AccountSubscriptionPlanKeep, new { itemId }),
            Url.RouteUrl(SubscriptionRouteNames.AccountSubscriptions),
            HttpContext.RequestAborted));
    }

    /// <summary>
    /// Shows what one plan costs and changes.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    /// <param name="plan">The id of the plan.</param>
    /// <param name="price">The id of its price, or nothing for a plan with one price.</param>
    [HttpGet("account/subscriptions/{itemId}/plan/review", Name = SubscriptionRouteNames.AccountSubscriptionPlanReview)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Review(string itemId, string plan, string price)
    {
        if (await FindOwnedAsync(itemId) is not { } subscription)
        {
            return NotFound();
        }

        var plans = Url.RouteUrl(SubscriptionRouteNames.AccountSubscriptionPlan, new { itemId });
        var review = await _pages.CreateReviewAsync(subscription, plan, price, isStaff: false, plans, plans, HttpContext.RequestAborted);

        return review is null ? RedirectToAction(nameof(Index), new { itemId }) : View(review);
    }

    /// <summary>
    /// Makes the change the subscriber agreed to.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    /// <param name="token">What was shown to the subscriber.</param>
    [HttpPost("account/subscriptions/{itemId}/plan")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Change(string itemId, string token)
    {
        if (await FindOwnedAsync(itemId) is not { } subscription)
        {
            return NotFound();
        }

        return await _pages.ChangeAsync(subscription.ItemId, token, subscription.OwnerId, HttpContext.RequestAborted)
            ? RedirectToRoute(SubscriptionRouteNames.AccountSubscriptions)
            : RedirectToAction(nameof(Index), new { itemId });
    }

    /// <summary>
    /// Takes back a change that waits for the end of the paid period.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    [HttpPost("account/subscriptions/{itemId}/plan/keep", Name = SubscriptionRouteNames.AccountSubscriptionPlanKeep)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Keep(string itemId)
    {
        if (await FindOwnedAsync(itemId) is not { } subscription)
        {
            return NotFound();
        }

        await _pages.KeepAsync(subscription.ItemId, subscription.OwnerId, HttpContext.RequestAborted);

        return RedirectToRoute(SubscriptionRouteNames.AccountSubscriptions);
    }

    // One customer can't change another's subscription by guessing an id, nor learn that it exists.
    private async Task<Subscription> FindOwnedAsync(string itemId)
    {
        var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(itemId) ||
            string.IsNullOrEmpty(ownerId) ||
            !await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageOwnSubscriptions))
        {
            return null;
        }

        return await _subscriptions.FindByIdAsync(itemId, HttpContext.RequestAborted) is { } subscription &&
            string.Equals(subscription.OwnerId, ownerId, StringComparison.Ordinal)
                ? subscription
                : null;
    }
}
