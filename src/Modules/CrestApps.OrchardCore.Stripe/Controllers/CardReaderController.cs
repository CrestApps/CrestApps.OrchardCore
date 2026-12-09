using CrestApps.OrchardCore.Commerce.Api;
using CrestApps.OrchardCore.Stripe.AI;
using CrestApps.OrchardCore.Stripe.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Modules;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.Controllers;

[Admin]
[RequireFeatures(Commerce.CommerceConstants.Features.PointOfSale)]
public sealed class CardReaderController(IAuthorizationService authorization, StripeClient client) : Controller
{
    [HttpGet]
    [Admin("payments/card-readers/pair", "PairStripeCardReader")]
    public async Task<IActionResult> Pair()
        => await authorization.AuthorizeAsync(User, ListCardReadersTool.Manage) ? View() : Forbid();

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("payments/card-readers/pair", "PairStripeCardReaderPost")]
    public async Task<IActionResult> Pair([FromForm] string code, [FromForm] string label, [FromForm] string location,
        [FromForm] string line, [FromForm] string city, [FromForm] string region, [FromForm] string postalCode, [FromForm] string country)
    {
        if (!await authorization.AuthorizeAsync(User, ListCardReadersTool.Manage))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(location) &&
            (string.IsNullOrWhiteSpace(line) || string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(country)))
        {
            ViewData["Invalid"] = true;
            return View();
        }

        try
        {
            await StripeTerminalReaders.PairAsync(client, new ApiRegisterReaderRequest
            {
                RegistrationCode = code,
                Label = label,
                StripeLocationId = location?.Trim(),
                Address = new ApiAddress(null, null, line, null, null, city, region, postalCode, null, country, null),
            }, HttpContext.RequestAborted);
            TempData["ReaderPaired"] = true;
            return RedirectToAction(nameof(Pair));
        }
        catch (StripeException)
        {
            ViewData["Failed"] = true;
            return View();
        }
    }
}
