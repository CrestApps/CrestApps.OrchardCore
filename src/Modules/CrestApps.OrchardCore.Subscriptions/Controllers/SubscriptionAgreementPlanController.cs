using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// Where staff change a subscriber's plan, with the same amounts and the same rules the subscriber has.
/// </summary>
public sealed class SubscriptionAgreementPlanController : Controller
{
    private const string AgreementDetailRouteName = "SubscriptionAgreementsDetail";

    private readonly ISubscriptionManager _subscriptions;
    private readonly IAuthorizationService _authorizationService;
    private readonly SubscriptionPlanPages _pages;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionAgreementPlanController"/> class.
    /// </summary>
    /// <param name="subscriptions">The subscriptions.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="pages">The pages and what they do.</param>
    public SubscriptionAgreementPlanController(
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
    [HttpGet]
    [Admin("subscription-agreements/plan/{itemId}", "SubscriptionAgreementPlan")]
    public Task<IActionResult> Index(string itemId)
        => WithSubscriptionAsync(itemId, async subscription => View(CreatePage(subscription, await _pages.CreatePickerAsync(
            subscription,
            isStaff: true,
            offer => Url.Action(nameof(Review), new { itemId, plan = offer.Plan.ContentItemId, price = offer.PriceId }),
            Url.Action(nameof(Keep), new { itemId }),
            Url.RouteUrl(AgreementDetailRouteName, new { itemId }),
            HttpContext.RequestAborted))));

    /// <summary>
    /// Shows what one plan costs and changes.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    /// <param name="plan">The id of the plan.</param>
    /// <param name="price">The id of its price, or nothing for a plan with one price.</param>
    [HttpGet]
    [Admin("subscription-agreements/plan/{itemId}/review", "SubscriptionAgreementPlanReview")]
    public Task<IActionResult> Review(string itemId, string plan, string price)
        => WithSubscriptionAsync(itemId, async subscription =>
        {
            var review = await _pages.CreateReviewAsync(
                subscription,
                plan,
                price,
                isStaff: true,
                Url.Action(nameof(Change), new { itemId }),
                Url.Action(nameof(Index), new { itemId }),
                HttpContext.RequestAborted);

            return review is null ? RedirectToAction(nameof(Index), new { itemId }) : View(CreatePage(subscription, review));
        });

    /// <summary>
    /// Makes the change.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    /// <param name="token">What was shown on the page.</param>
    [HttpPost]
    [Admin("subscription-agreements/plan/{itemId}/change", "SubscriptionAgreementPlanChange")]
    public Task<IActionResult> Change(string itemId, string token)
        => WithSubscriptionAsync(itemId, async subscription =>
            await _pages.ChangeAsync(subscription.ItemId, token, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted)
                ? RedirectToRoute(AgreementDetailRouteName, new { itemId })
                : RedirectToAction(nameof(Index), new { itemId }));

    /// <summary>
    /// Takes back a change that waits for the end of the paid period.
    /// </summary>
    /// <param name="itemId">The id of the subscription.</param>
    [HttpPost]
    [Admin("subscription-agreements/plan/{itemId}/keep", "SubscriptionAgreementPlanKeep")]
    public Task<IActionResult> Keep(string itemId)
        => WithSubscriptionAsync(itemId, async subscription =>
        {
            await _pages.KeepAsync(subscription.ItemId, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

            return RedirectToRoute(AgreementDetailRouteName, new { itemId });
        });

    private static SubscriptionAgreementPlanViewModel CreatePage(Subscription subscription, IShape content)
        => new() { Subscription = subscription, Content = content };

    private async Task<IActionResult> WithSubscriptionAsync(string itemId, Func<Subscription, Task<IActionResult>> action)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageSubscriptions))
        {
            return Forbid();
        }

        return !string.IsNullOrEmpty(itemId) && await _subscriptions.FindByIdAsync(itemId, HttpContext.RequestAborted) is { } subscription
            ? await action(subscription)
            : NotFound();
    }
}
