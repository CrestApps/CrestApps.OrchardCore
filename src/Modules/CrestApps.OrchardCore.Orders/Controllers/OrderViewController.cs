using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Orders.Controllers;

/// <summary>
/// The pages a guest reaches without signing in: an order opened from its signed link, and Find my order, which emails
/// those links to the address an order was placed with. Each page's content is a shape (<c>GuestOrder</c>,
/// <c>GuestOrderInvalid</c>, <c>OrderLookup</c>, <c>OrderLookupSent</c>) that a theme can override.
/// </summary>
public sealed class OrderViewController : Controller
{
    private readonly IOrderStore _orderStore;
    private readonly IOrderLinkService _orderLinks;
    private readonly GuestOrderLookupService _lookup;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IStringLocalizer S;

    public OrderViewController(
        IOrderStore orderStore,
        IOrderLinkService orderLinks,
        GuestOrderLookupService lookup,
        IShapeFactory shapeFactory,
        IStringLocalizer<OrderViewController> stringLocalizer)
    {
        _orderStore = orderStore;
        _orderLinks = orderLinks;
        _lookup = lookup;
        _shapeFactory = shapeFactory;
        S = stringLocalizer;
    }

    [HttpGet("orders/view/{token}", Name = OrderConstants.RouteNames.View)]
    public async Task<IActionResult> Index(
        string token,
        [FromServices] IDisplayManager<Order> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] OrderPayLinks payLinks)
    {
        var orderId = _orderLinks.GetOrderId(token);
        var order = string.IsNullOrEmpty(orderId) ? null : await _orderStore.FindByIdAsync(orderId);

        // A link that was altered, expired or names an order that was never placed shows nothing about any order. An
        // order the store sent the buyer to pay shows before it's paid.
        if (order is null || order.Status == OrderStatus.Canceled || (order.Status == OrderStatus.Draft && order.Invoice?.SentUtc is null))
        {
            return View("Invalid", await _shapeFactory.CreateAsync("GuestOrderInvalid"));
        }

        var sections = await displayManager.BuildDisplayAsync(order, updateModelAccessor.ModelUpdater, OrderConstants.DisplayTypes.Detail);
        var payUrl = await payLinks.GetPayUrlAsync(order, Url.RouteUrl("GuestOrderPay", new { token }));
        var registerUrl = order.UserId is null && User.Identity?.IsAuthenticated != true
            ? Url.Action("Register", "Registration", new { area = "OrchardCore.Users" })
            : null;

        return View(await _shapeFactory.CreateAsync<OrderViewViewModel>("GuestOrder", model =>
        {
            model.Order = order;
            model.Sections = sections;
            model.PayUrl = payUrl;
            model.RegisterUrl = registerUrl;
            model.InvoiceUrl = Url.RouteUrl("GuestOrderInvoice", new { token });
        }));
    }

    /// <summary>
    /// The invoice of an order opened from its signed link, to print or save as a PDF.
    /// </summary>
    [HttpGet("orders/view/{token}/invoice", Name = "GuestOrderInvoice")]
    public async Task<IActionResult> Invoice(string token, [FromServices] OrderDocumentBuilder documents)
    {
        var orderId = _orderLinks.GetOrderId(token);
        var order = string.IsNullOrEmpty(orderId) ? null : await _orderStore.FindByIdAsync(orderId);

        if (order is null || order.Status is OrderStatus.Canceled)
        {
            return View("Invalid", await _shapeFactory.CreateAsync("GuestOrderInvalid"));
        }

        // Invoiced by another module (Invoicing): its invoice is the order's invoice, a sent draft order's included.
        if (await OrderDocumentLinks.GetInvoiceUrlAsync(HttpContext.RequestServices.GetServices<IOrderDocumentSender>(), order, forStaff: false, HttpContext.RequestAborted) is { } invoiceUrl)
        {
            return Redirect(invoiceUrl);
        }

        if (order.Status is OrderStatus.Draft)
        {
            return View("Invalid", await _shapeFactory.CreateAsync("GuestOrderInvalid"));
        }

        var document = await documents.BuildInvoiceAsync(order, HttpContext.RequestAborted);

        return View(await _shapeFactory.CreateAsync<OrderDocumentViewModel>("OrderInvoice", model => OrdersAdminController.Copy(document, model)));
    }

    [HttpGet("orders/track", Name = "OrdersTrack")]
    public async Task<IActionResult> Track()
        => View(await _shapeFactory.CreateAsync<TrackOrderViewModel>("OrderTrack", model => { }));

    [HttpPost("orders/track")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(OrderConstants.FindRateLimitGroup)]
    public async Task<IActionResult> Track(TrackOrderViewModel model)
    {
        // Both must match, and the guesses are limited, so a number alone or an email alone shows nothing.
        var order = await _lookup.FindAsync(model.OrderNumber, model.Email, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.RequestAborted);

        if (order is not null && await _orderLinks.CreateUrlAsync(order) is { } url)
        {
            return Redirect(url);
        }

        return View(await _shapeFactory.CreateAsync<TrackOrderViewModel>("OrderTrack", shape =>
        {
            shape.OrderNumber = model.OrderNumber;
            shape.Email = model.Email;
            shape.NotFound = true;
        }));
    }

    [HttpGet("orders/find", Name = OrderConstants.RouteNames.Find)]
    public async Task<IActionResult> Find()
        => View(await LookupShapeAsync("OrderLookup", email: null));

    [HttpPost("orders/find")]
    [ValidateAntiForgeryToken]
    [RateLimitGroup(OrderConstants.FindRateLimitGroup)]
    public async Task<IActionResult> Find(FindOrderViewModel model)
    {
        // The answer is the same whether or not there are orders, so the page never tells who has bought here. The
        // limits keep it from being used to send someone a flood of email.
        if (!await _lookup.EmailLinksAsync(model.Email, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.RequestAborted))
        {
            ModelState.AddModelError(nameof(model.Email), S["Enter the email you placed the order with."]);

            return View(await LookupShapeAsync("OrderLookup", model.Email));
        }

        return View("FindSent", await LookupShapeAsync("OrderLookupSent", model.Email.Trim()));
    }

    // Find my order and its answer are the OrderLookup and OrderLookupSent shapes, so a theme can override them.
    private ValueTask<IShape> LookupShapeAsync(string shapeType, string email)
        => _shapeFactory.CreateAsync<FindOrderViewModel>(shapeType, model => model.Email = email);

    // What is still owed on an order paid later, payable from its own link.
}
