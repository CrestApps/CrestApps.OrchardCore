using System.Security.Claims;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.DisplayManagement;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Orders.Controllers;

/// <summary>
/// Pays an order the store sent the buyer: opens its checkout, or the one already open, from the order's signed link
/// or from the buyer's account.
/// </summary>
public sealed class OrderPayController : Controller
{
    private readonly IOrderStore _orders;
    private readonly IOrderLinkService _links;
    private readonly ICheckoutEngine _engine;
    private readonly ICheckoutSessionStore _sessions;
    private readonly IAuthorizationService _authorizationService;
    private readonly OrderPayLinks _payLinks;
    private readonly IAttemptLimiter _limiter;
    private readonly IShapeFactory _shapeFactory;

    public OrderPayController(
        IOrderStore orders,
        IOrderLinkService links,
        ICheckoutEngine engine,
        ICheckoutSessionStore sessions,
        IAuthorizationService authorizationService,
        OrderPayLinks payLinks,
        IAttemptLimiter limiter,
        IShapeFactory shapeFactory)
    {
        _orders = orders;
        _links = links;
        _engine = engine;
        _sessions = sessions;
        _authorizationService = authorizationService;
        _payLinks = payLinks;
        _limiter = limiter;
        _shapeFactory = shapeFactory;
    }

    [HttpGet("orders/view/{token}/pay", Name = OrderConstants.RouteNames.Pay)]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Start)]
    public async Task<IActionResult> Guest(string token)
    {
        var orderId = string.IsNullOrEmpty(token) ? null : _links.GetOrderId(token);
        var order = string.IsNullOrEmpty(orderId) ? null : await _orders.FindByIdAsync(orderId, HttpContext.RequestAborted);

        return order is null
            ? NotFound()
            : await PayAsync(order, Url.RouteUrl(OrderConstants.RouteNames.View, new { token }), Url.RouteUrl(OrderConstants.RouteNames.Pay, new { token }), opensUnsent: false);
    }

    [HttpGet("account/orders/{orderId}/pay", Name = "AccountOrderPay")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Start)]
    public async Task<IActionResult> Account(string orderId)
    {
        var order = string.IsNullOrEmpty(orderId) ? null : await _orders.FindByIdAsync(orderId, HttpContext.RequestAborted);

        if (order is null ||
            !string.Equals(order.UserId, User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal) ||
            !await _authorizationService.AuthorizeAsync(User, OrderPermissions.ViewOwnOrders))
        {
            return NotFound();
        }

        // As AccountOrdersController.Detail decides it.
        var opensUnsent = order.Quote is not null || order.Approval is not null;

        return await PayAsync(order, Url.RouteUrl("AccountOrder", new { orderId }), Url.RouteUrl("AccountOrderPay", new { orderId }), opensUnsent);
    }

    private async Task<IActionResult> PayAsync(Order order, string orderUrl, string payUrl, bool opensUnsent)
    {
        // Paid already, canceled, or not an order to pay this way: the order's page says where it stands.
        if (!_payLinks.CanPayByLink(order))
        {
            return Redirect(orderUrl);
        }

        if (order.Status == OrderStatus.AwaitingPayment && !string.IsNullOrEmpty(order.CheckoutSessionId) &&
            await _sessions.GetAsync(order.CheckoutSessionId, CheckoutSessionStatus.Pending) is { } open)
        {
            return RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = open.SessionId });
        }

        // A link opened again (a second click) goes back to the checkout it opened. Only a checkout this browser or
        // account owns is reused: one a link scanner, a mail preview or another device opened first belongs to that client,
        // and sending the buyer to it would only show them a 404 until it expires.
        if (await _sessions.GetByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, cancellationToken: HttpContext.RequestAborted) is { Status: CheckoutSessionStatus.Pending } pending &&
            await _sessions.GetAsync(pending.SessionId, CheckoutSessionStatus.Pending, HttpContext.RequestAborted) is { } owned)
        {
            return RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = owned.SessionId, step = owned.CurrentStep });
        }

        // Every other open starts a checkout, so what keeps scanners from piling them up is a limit per network.
        if (await _limiter.AcquireForShopperAsync(CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, HttpContext, cancellationToken: HttpContext.RequestAborted) is { Allowed: false } refused)
        {
            ThrottlingServiceCollectionExtensions.SetTooManyRequests(HttpContext, refused.RetryAfter);

            return View("Refused", await _shapeFactory.CreateAsync<OrderPayRefusedViewModel>("OrderPayRefused", model =>
            {
                model.MinutesToWait = ThrottlingServiceCollectionExtensions.GetMinutesToWait(refused.RetryAfter);
                model.PayUrl = payUrl;

                // Before the store sent the order, its page may not open, so there is nothing to link to.
                model.OrderUrl = order.Status == OrderStatus.Draft && order.Invoice?.SentUtc is null && !opensUnsent ? null : orderUrl;
            }));
        }

        var session = await _engine.StartAsync(new StartCheckoutRequest
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, HttpContext.RequestAborted);

        return RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = session.SessionId, step = session.CurrentStep });
    }
}
