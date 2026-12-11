using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Markets.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Markets.Controllers;

/// <summary>
/// Commerce › Markets: the countries the store sells to, each group with its currency, rate, rounding, language and
/// tax.
/// </summary>
[Admin("markets/{action}/{itemId?}", "Markets{action}")]
public sealed class MarketsAdminController : Controller
{
    private readonly IMarketStore _markets;
    private readonly IShopperCurrency _shopperCurrency;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<Market> _editorDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;

    public MarketsAdminController(
        IMarketStore markets,
        IShopperCurrency shopperCurrency,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IDisplayManager<Market> editorDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IClock clock,
        IHtmlLocalizer<MarketsAdminController> htmlLocalizer)
    {
        _markets = markets;
        _shopperCurrency = shopperCurrency;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _editorDisplayManager = editorDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _clock = clock;
        H = htmlLocalizer;
    }

    [Admin("markets", "Markets")]
    public async Task<IActionResult> Index(PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, markets) = await _markets.PageAsync(pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var pagerShape = await shapeFactory.PagerAsync(pager, count, new RouteData());

        return View(new MarketsIndexViewModel
        {
            StoreCurrency = await GetStoreCurrencyAsync(),
            List = new AdminListContext<Market>
            {
                Source = markets,
                Pager = (IShape)pagerShape,
            },
        });
    }

    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        var market = new Market();

        return View("Edit", new MarketEditViewModel
        {
            Editor = await _editorDisplayManager.BuildEditorAsync(market, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        var market = new Market { ItemId = IdGenerator.GenerateId(), CreatedUtc = _clock.UtcNow };
        var model = new MarketEditViewModel
        {
            Editor = await _editorDisplayManager.UpdateEditorAsync(market, _updateModelAccessor.ModelUpdater, isNew: true),
        };

        if (!ModelState.IsValid)
        {
            return View("Edit", model);
        }

        await _markets.CreateAsync(market);
        await _notifier.SuccessAsync(H["The market was added. Shoppers in its countries now see prices in {0}.", market.Currency]);

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        if (await _markets.FindByIdAsync(itemId) is not { } market)
        {
            return NotFound();
        }

        return View(new MarketEditViewModel
        {
            ItemId = market.ItemId,
            Editor = await _editorDisplayManager.BuildEditorAsync(market, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        if (await _markets.FindByIdAsync(itemId) is not { } market)
        {
            return NotFound();
        }

        var model = new MarketEditViewModel
        {
            ItemId = market.ItemId,
            Editor = await _editorDisplayManager.UpdateEditorAsync(market, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        market.ModifiedUtc = _clock.UtcNow;
        await _markets.UpdateAsync(market);
        await _notifier.SuccessAsync(H["The market was saved."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketsPermissions.ManageMarkets))
        {
            return Forbid();
        }

        if (await _markets.FindByIdAsync(itemId) is not { } market)
        {
            return NotFound();
        }

        await _markets.DeleteAsync(market);
        await _notifier.SuccessAsync(H["The market was deleted. Its shoppers now see the store's own prices."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Returns the two-letter country codes in a list typed by hand, upper-cased and without repeats.
    /// </summary>
    internal static List<string> ParseCountries(string value)
        => MarketRules.ParseCountries(value);

    private async Task<string> GetStoreCurrencyAsync()
        => await _shopperCurrency.GetStoreCurrencyAsync(HttpContext.RequestAborted);
}
