using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Orders.Controllers;

/// <summary>
/// The cart page's Checkout button: turns the cart into an order and opens its checkout.
/// </summary>
public sealed class CartCheckoutController : Controller
{
    private readonly CartCheckoutService _cartCheckout;
    private readonly ICartPageBuilder _cartPageBuilder;
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public CartCheckoutController(
        CartCheckoutService cartCheckout,
        ICartPageBuilder cartPageBuilder,
        IShapeFactory shapeFactory,
        INotifier notifier,
        IHtmlLocalizer<CartCheckoutController> htmlLocalizer)
    {
        _cartCheckout = cartCheckout;
        _cartPageBuilder = cartPageBuilder;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [HttpPost("cart/checkout", Name = CartConstants.RouteNames.Checkout)]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Start)]
    public async Task<IActionResult> Checkout()
    {
        var result = await _cartCheckout.StartAsync(User, ClientNetworkKey.ForShopper(HttpContext), HttpContext.RequestAborted);

        if (result.Failure == CartCheckoutFailure.TooManyRequests)
        {
            ThrottlingServiceCollectionExtensions.SetTooManyRequests(HttpContext, result.RetryAfter);

            var cart = await _cartPageBuilder.BuildAsync(HttpContext.RequestAborted);

            return View("Refused", await _shapeFactory.CreateAsync<CartCheckoutRefusedViewModel>("CartCheckoutRefused", model =>
            {
                model.MinutesToWait = ThrottlingServiceCollectionExtensions.GetMinutesToWait(result.RetryAfter);
                model.Cart = cart;
            }));
        }

        if (!result.Succeeded)
        {
            foreach (var problem in result.Problems)
            {
                // A problem can name products, so it goes in as an argument, which is encoded.
                await _notifier.ErrorAsync(H["{0}", problem]);
            }

            return RedirectToRoute(CartConstants.RouteNames.Cart);
        }

        return RedirectToRoute(CheckoutConstants.RouteNames.Step, new
        {
            sessionId = result.Session.SessionId,
            step = result.Session.CurrentStep,
        });
    }

    /// <summary>
    /// Leads to the cart. A refused checkout shows the cart page at this address, and its forms, such as a recommended
    /// product's, return the buyer to the address they were on.
    /// </summary>
    [HttpGet("cart/checkout")]
    public IActionResult ReturnToCart()
        => RedirectToRoute(CartConstants.RouteNames.Cart);
}
