using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Subscriptions.Controllers;

/// <summary>
/// The page a signed link opens, where a subscriber changes the card of one subscription and pays a renewal that is owed,
/// without signing in. The link is the only key: it names one subscription, can't be altered and expires, and the page shows
/// nothing beyond that subscription's name, price and dates.
/// </summary>
public sealed class SubscriptionCardController : Controller
{
    private readonly SubscriptionCardService _cards;
    private readonly IShapeFactory _shapeFactory;
    private readonly IDisplayManager<SubscriptionAgreement> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionCardController"/> class.
    /// </summary>
    /// <param name="cards">Changes the card of a subscription.</param>
    /// <param name="displayManager">Builds what other features add to the page.</param>
    /// <param name="updateModelAccessor">Gives the display drivers the model updater.</param>
    /// <param name="shapeFactory">Builds the page a theme can override.</param>
    public SubscriptionCardController(
        SubscriptionCardService cards,
        IShapeFactory shapeFactory,
        IDisplayManager<SubscriptionAgreement> displayManager,
        IUpdateModelAccessor updateModelAccessor)
    {
        _cards = cards;
        _shapeFactory = shapeFactory;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
    }

    /// <summary>
    /// Shows the subscription a link names and the button that changes its card.
    /// </summary>
    /// <param name="token">The signed token of the link.</param>
    [HttpGet("subscriptions/card/{token}", Name = SubscriptionRouteNames.Card)]
    [RateLimitGroup(SubscriptionConstants.RateLimitGroups.SubscriptionCard)]
    public async Task<IActionResult> Index(string token)
        => await _cards.FindAsync(token, HttpContext.RequestAborted) is { } subscription
            ? await PageAsync(token, subscription, result: null)
            : await InvalidAsync();

    /// <summary>
    /// Starts changing the card: sends the subscriber to the payment provider's page, or shows what the provider answered.
    /// </summary>
    /// <param name="token">The signed token of the link.</param>
    [HttpPost("subscriptions/card/{token}")]
    [RateLimitGroup(SubscriptionConstants.RateLimitGroups.SubscriptionCard)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Change(string token)
    {
        if (await _cards.FindAsync(token, HttpContext.RequestAborted) is not { } subscription)
        {
            return await InvalidAsync();
        }

        var result = await _cards.BeginAsync(
            subscription,
            Url.RouteUrl(SubscriptionRouteNames.CardChanged, new { token }, Request.Scheme),
            Url.RouteUrl(SubscriptionRouteNames.Card, new { token }, Request.Scheme),
            HttpContext.RequestAborted);

        if (!string.IsNullOrEmpty(result?.RedirectUrl))
        {
            return Redirect(result.RedirectUrl);
        }

        return result is null
            ? RedirectToRoute(SubscriptionRouteNames.Card, new { token })
            : await PageAsync(token, subscription, result);
    }

    /// <summary>
    /// Finishes changing the card when the payment provider sends the subscriber back. Opening it again changes nothing more.
    /// </summary>
    /// <param name="token">The signed token of the link.</param>
    [HttpGet("subscriptions/card/{token}/done", Name = SubscriptionRouteNames.CardChanged)]
    [RateLimitGroup(SubscriptionConstants.RateLimitGroups.SubscriptionCard)]
    public async Task<IActionResult> Done(string token)
    {
        if (await _cards.FindAsync(token, HttpContext.RequestAborted) is not { } subscription)
        {
            return await InvalidAsync();
        }

        var values = Request.Query.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.OrdinalIgnoreCase);

        return await PageAsync(token, subscription, await _cards.CompleteAsync(subscription, values, HttpContext.RequestAborted));
    }

    private async Task<IActionResult> PageAsync(string token, Subscription subscription, RecurringPaymentMethodResult result)
    {
        KeepPrivate();

        // A payment taken just now changed the stored subscription.
        var current = result?.Payment is null ? subscription : await _cards.FindAsync(token, HttpContext.RequestAborted) ?? subscription;

        var additions = await _displayManager.BuildDisplayAsync(new SubscriptionAgreement(current), _updateModelAccessor.ModelUpdater, SubscriptionConstants.AgreementCustomerDisplayType);

        return View(nameof(Index), await _shapeFactory.CreateAsync<SubscriptionCardViewModel>("SubscriptionCard", model =>
        {
            model.Token = token;
            model.Subscription = current;
            model.Result = result;
            model.CanChange = _cards.CanChange(current);
            model.IsPaymentDue = SubscriptionCardService.IsPaymentDue(current);
            model.Additions = additions;
        }));
    }

    private async Task<IActionResult> InvalidAsync()
    {
        KeepPrivate();
        Response.StatusCode = StatusCodes.Status404NotFound;

        return View("Invalid", await _shapeFactory.CreateAsync("SubscriptionCardInvalid"));
    }

    // The address is a key, so it is not stored, indexed or told to another site.
    private void KeepPrivate()
    {
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex";
    }
}
