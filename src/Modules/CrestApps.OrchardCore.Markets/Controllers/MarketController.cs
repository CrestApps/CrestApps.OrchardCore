using CrestApps.OrchardCore.Markets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Markets.Controllers;

/// <summary>
/// The storefront's market picker: keeps the market a shopper picks, and switches the storefront to its language. The
/// picker posts its form; the switch link (<see cref="MarketsConstants.SwitchRouteName"/>) does the same from a link, such
/// as the one the store's assistant gives a shopper, as Orchard Core's culture picker link switches the language.
/// </summary>
public sealed class MarketController : Controller
{
    private static readonly TimeSpan _cookieLifetime = TimeSpan.FromDays(365);

    private readonly ShopperMarketService _markets;
    private readonly ILocalizationService _localizationService;
    private readonly IClock _clock;

    public MarketController(
        ShopperMarketService markets,
        ILocalizationService localizationService,
        IClock clock)
    {
        _markets = markets;
        _localizationService = localizationService;
        _clock = clock;
    }

    [HttpPost("market")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Choose(string marketId, string returnUrl)
        => KeepAsync(marketId, returnUrl);

    [HttpGet("market/switch", Name = MarketsConstants.SwitchRouteName)]
    public Task<IActionResult> Switch(string marketId, string returnUrl)
        => KeepAsync(marketId, returnUrl);

    // Keeps the market picked in a cookie, or forgets it for the store's own prices, and goes back to the page.
    private async Task<IActionResult> KeepAsync(string marketId, string returnUrl)
    {
        var market = ShopperMarketService.Find(await _markets.GetMarketsAsync(HttpContext.RequestAborted), marketId);
        var options = new CookieOptions
        {
            Expires = _clock.UtcNow.Add(_cookieLifetime),
            HttpOnly = true,
            IsEssential = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = string.IsNullOrEmpty(Request.PathBase) ? "/" : Request.PathBase.Value,
        };

        // None picked is the store's own prices.
        if (market is null)
        {
            Response.Cookies.Delete(MarketsConstants.CookieName, options);
        }
        else
        {
            Response.Cookies.Append(MarketsConstants.CookieName, market.ItemId, options);

            if (!string.IsNullOrEmpty(market.Culture) &&
                (await _localizationService.GetSupportedCulturesAsync()).Contains(market.Culture, StringComparer.OrdinalIgnoreCase))
            {
                Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName, CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(market.Culture)), options);
            }
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect("~/");
    }
}
