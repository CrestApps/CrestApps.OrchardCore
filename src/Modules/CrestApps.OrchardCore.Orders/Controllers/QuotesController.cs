using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Orders.Controllers;

/// <summary>
/// A signed-in buyer's side of quotes: asking for one from their cart, and turning one down.
/// </summary>
[Authorize]
public sealed class QuotesController : Controller
{
    private readonly QuoteService _quotes;
    private readonly IOrderStore _orders;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public QuotesController(
        QuoteService quotes,
        IOrderStore orders,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IHtmlLocalizer<QuotesController> htmlLocalizer,
        IStringLocalizer<QuotesController> stringLocalizer)
    {
        _quotes = quotes;
        _orders = orders;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [HttpGet("cart/quote", Name = "QuoteRequest")]
    [ActionName("Request")]
    public async Task<IActionResult> RequestQuote()
    {
        if (!await _quotes.CanRequestAsync(User))
        {
            return NotFound();
        }

        return View("Request", await _shapeFactory.CreateAsync<QuoteRequestViewModel>("QuoteRequest", _ => { }));
    }

    [HttpPost("cart/quote")]
    [ValidateAntiForgeryToken]
    [ActionName("Request")]
    public async Task<IActionResult> RequestQuotePost(QuoteRequestViewModel model, [FromServices] IAttemptLimiter limiter)
    {
        if (!await _quotes.CanRequestAsync(User))
        {
            return NotFound();
        }

        // Every request makes a record, so it is held to the store's limit on checkouts started per client.
        if (await limiter.AcquireForShopperAsync(CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, HttpContext, signedInByUser: true, HttpContext.RequestAborted) is { Allowed: false } refused)
        {
            ThrottlingServiceCollectionExtensions.SetTooManyRequests(HttpContext, refused.RetryAfter);

            return await RequestFormAsync(model, [S.Plural(
                ThrottlingServiceCollectionExtensions.GetMinutesToWait(refused.RetryAfter),
                "Your request isn't sent: there were too many requests and checkouts in a short time. Try again in 1 minute.",
                "Your request isn't sent: there were too many requests and checkouts in a short time. Try again in {0} minutes.")]);
        }

        var (quote, problems) = await _quotes.RequestAsync(User, model?.Message, model?.PurchaseOrderNumber, HttpContext.RequestAborted);

        if (quote is null)
        {
            return await RequestFormAsync(model, problems);
        }

        await _notifier.SuccessAsync(H["Thanks: we've got your request, {0}. We'll email you the quote.", quote.OrderNumber]);

        return RedirectToRoute("AccountOrder", new { orderId = quote.ItemId });
    }

    [HttpPost("account/orders/{orderId}/decline-quote", Name = "AccountQuoteDecline")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(string orderId)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (await _orders.FindByIdAsync(orderId, HttpContext.RequestAborted) is not { } order || order.UserId != userId)
        {
            return NotFound();
        }

        if (await _quotes.DeclineAsync(order, User.Identity?.Name, HttpContext.RequestAborted))
        {
            await _notifier.InformationAsync(H["You turned down quote {0}.", order.OrderNumber]);
        }

        return RedirectToRoute("AccountOrder", new { orderId });
    }

    // The form again, with what the buyer typed and why it wasn't sent.
    private async Task<ViewResult> RequestFormAsync(QuoteRequestViewModel posted, IReadOnlyList<string> problems)
    {
        return View("Request", await _shapeFactory.CreateAsync<QuoteRequestViewModel>("QuoteRequest", form =>
        {
            form.Message = posted?.Message;
            form.PurchaseOrderNumber = posted?.PurchaseOrderNumber;
            form.Problems = problems;
        }));
    }
}
