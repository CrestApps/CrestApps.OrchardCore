using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Inventory.Controllers;

/// <summary>
/// Takes a shopper's request to be emailed when a sold-out product is back.
/// </summary>
public sealed class StockAlertsController : Controller
{
    private readonly StockAlertService _alerts;
    private readonly StockAlertRequestLimiter _limiter;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public StockAlertsController(StockAlertService alerts, StockAlertRequestLimiter limiter, INotifier notifier, IHtmlLocalizer<StockAlertsController> htmlLocalizer)
    {
        _alerts = alerts;
        _limiter = limiter;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [HttpPost("stock/alerts", Name = "StockAlertSubscribe")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Subscribe(string contentItemId, string variantId, string email, string returnUrl)
    {
        StockAlertResult result;

        // A visitor sends a limited number of requests an hour, on top of the limit per email address.
        if (!_limiter.TryCount(HttpContext.Connection.RemoteIpAddress?.ToString()))
        {
            result = StockAlertResult.Failure(H["Too many requests from here. Try again in an hour."].Value);
        }
        else
        {
            result = await _alerts.SubscribeAsync(contentItemId, variantId, email, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);
        }

        if (Request.Headers.Accept.Any(value => value?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true))
        {
            return Json(new { succeeded = result.Succeeded, message = result.Message });
        }

        var message = new LocalizedHtmlString(result.Message, "{0}", false, result.Message);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(message);
        }
        else
        {
            await _notifier.ErrorAsync(message);
        }

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect("~/");
    }
}
