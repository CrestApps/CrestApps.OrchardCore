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
using YesSql;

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
    private readonly OrderCurrencyService _currencies;
    private readonly OrderCurrencyIssues _issues;
    private readonly OrderOpenCheckouts _openCheckouts;
    private readonly ISession _session;
    private readonly IAttemptLimiter _limiter;
    private readonly IShapeFactory _shapeFactory;

    public OrderPayController(
        IOrderStore orders,
        IOrderLinkService links,
        ICheckoutEngine engine,
        ICheckoutSessionStore sessions,
        IAuthorizationService authorizationService,
        OrderPayLinks payLinks,
        OrderCurrencyService currencies,
        OrderCurrencyIssues issues,
        OrderOpenCheckouts openCheckouts,
        ISession session,
        IAttemptLimiter limiter,
        IShapeFactory shapeFactory)
    {
        _orders = orders;
        _links = links;
        _engine = engine;
        _sessions = sessions;
        _authorizationService = authorizationService;
        _payLinks = payLinks;
        _currencies = currencies;
        _issues = issues;
        _openCheckouts = openCheckouts;
        _session = session;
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
        var opensUnsent = order.Quote is not null || order.GetOwnApproval() is not null;

        return await PayAsync(order, Url.RouteUrl("AccountOrder", new { orderId }), Url.RouteUrl("AccountOrderPay", new { orderId }), opensUnsent);
    }

    private async Task<IActionResult> PayAsync(Order order, string orderUrl, string payUrl, bool opensUnsent)
    {
        // Paid already, canceled, or not an order to pay this way: the order's page says where it stands.
        if (!_payLinks.IsWaitingForPayment(order))
        {
            return Redirect(orderUrl);
        }

        if (OrderCurrencyService.IsOnHold(order))
        {
            // Its page says that the store has to check it, and staff find it listed. A payment that is on its way tells its
            // currency once it arrives.
            if (!await _currencies.EnsureAsync(order, HttpContext.RequestAborted))
            {
                await _issues.ReportUnpayableAsync(order, await _currencies.IsBeingPaidAsync(order, HttpContext.RequestAborted), HttpContext.RequestAborted);

                return Redirect(orderUrl);
            }

            try
            {
                await _session.SaveChangesAsync(HttpContext.RequestAborted);
            }
            catch (ConcurrencyException)
            {
                // The update reached the order at the same moment, so it's read again.
                return LocalRedirect(Request.PathBase + Request.Path);
            }
        }

        // A checkout opened before the order got its currency bills another one, so the buyer gets a new one.
        if (order.Status == OrderStatus.AwaitingPayment && !string.IsNullOrEmpty(order.CheckoutSessionId) &&
            await _sessions.GetAsync(order.CheckoutSessionId, CheckoutSessionStatus.Pending) is { } open &&
            await _currencies.CanPayThroughAsync(order, open, HttpContext.RequestAborted))
        {
            return RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = open.SessionId });
        }

        // A link opened again (a second click) goes back to the checkout it opened. Only a checkout this browser or
        // account owns is reused: one a link scanner, a mail preview or another device opened first belongs to that client,
        // and sending the buyer to it would only show them a 404 until it expires.
        if (await _sessions.GetByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, cancellationToken: HttpContext.RequestAborted) is { Status: CheckoutSessionStatus.Pending } pending &&
            await _sessions.GetAsync(pending.SessionId, CheckoutSessionStatus.Pending, HttpContext.RequestAborted) is { } owned &&
            await _currencies.CanPayThroughAsync(order, owned, HttpContext.RequestAborted))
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

        try
        {
            // One that bills another currency can't be paid any more. It's closed, so the new one gets what it holds, such as the
            // use of a promotion code. When a payment in it may still go through, the new one says so once the buyer pays.
            await _openCheckouts.CloseInOtherCurrenciesAsync(order, HttpContext.RequestAborted);

            // The order goes back to a draft as its checkout closes, so the new one reads it again.
            _session.Detach(order, OrderConstants.CollectionName);
        }
        catch (ConcurrencyException)
        {
            // The buyer's payment changed at the same moment, so the order is read again.
            return LocalRedirect(Request.PathBase + Request.Path);
        }

        var session = await _engine.StartAsync(new StartCheckoutRequest
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, HttpContext.RequestAborted);

        return RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = session.SessionId, step = session.CurrentStep });
    }
}
