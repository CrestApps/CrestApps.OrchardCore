using System.Globalization;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Marketplace.Controllers;

/// <summary>
/// Commerce › Vendors: the marketplace's sellers, what each has earned, and paying them out.
/// </summary>
[Admin("vendors/{action}/{itemId?}", "Vendors{action}")]
public sealed class VendorsAdminController : Controller
{
    private readonly IVendorStore _vendors;
    private readonly IVendorEarningStore _earnings;
    private readonly IVendorPayoutStore _payouts;
    private readonly MarketplaceService _marketplace;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;
    private readonly IDisplayManager<Vendor> _editorDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public VendorsAdminController(
        IVendorStore vendors,
        IVendorEarningStore earnings,
        IVendorPayoutStore payouts,
        MarketplaceService marketplace,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IDisplayManager<Vendor> editorDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IClock clock,
        IHtmlLocalizer<VendorsAdminController> htmlLocalizer,
        IStringLocalizer<VendorsAdminController> stringLocalizer)
    {
        _vendors = vendors;
        _earnings = earnings;
        _payouts = payouts;
        _marketplace = marketplace;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        _editorDisplayManager = editorDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _clock = clock;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("vendors", "Vendors")]
    public async Task<IActionResult> Index(string q, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, vendors) = await _vendors.PageAsync(q, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        return View(new VendorsIndexViewModel
        {
            Search = q,
            List = new AdminListContext<Vendor>
            {
                Source = vendors,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        ViewData["IsNew"] = true;

        return View("Edit", new VendorEditViewModel
        {
            Editor = await _editorDisplayManager.BuildEditorAsync(new Vendor(), _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        var now = _clock.UtcNow;
        var vendor = new Vendor { ItemId = global::OrchardCore.IdGenerator.GenerateId(), CreatedUtc = now, ModifiedUtc = now };
        var model = new VendorEditViewModel
        {
            Editor = await _editorDisplayManager.UpdateEditorAsync(vendor, _updateModelAccessor.ModelUpdater, isNew: true),
        };

        if (!ModelState.IsValid)
        {
            ViewData["IsNew"] = true;

            return View("Edit", model);
        }

        await _vendors.CreateAsync(vendor);
        await _notifier.SuccessAsync(H["The vendor was added. Choose it on its products, under Vendor."]);

        return RedirectToAction(nameof(Detail), new { itemId = vendor.ItemId });
    }

    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        if (await _vendors.FindByIdAsync(itemId) is not { } vendor)
        {
            return NotFound();
        }

        return View(new VendorEditViewModel
        {
            Editor = await _editorDisplayManager.BuildEditorAsync(vendor, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        if (await _vendors.FindByIdAsync(itemId) is not { } vendor)
        {
            return NotFound();
        }

        var model = new VendorEditViewModel
        {
            Editor = await _editorDisplayManager.UpdateEditorAsync(vendor, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        vendor.ModifiedUtc = _clock.UtcNow;
        await _vendors.UpdateAsync(vendor);
        await _notifier.SuccessAsync(H["The vendor was saved."]);

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    public async Task<IActionResult> Detail(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        if (await _vendors.FindByIdAsync(itemId) is not { } vendor)
        {
            return NotFound();
        }

        if (HttpContext.RequestServices.GetService<StripeConnectVendorService>() is { } stripe)
        {
            await stripe.RefreshAsync(vendor, HttpContext.RequestAborted);
        }

        var earnings = await _earnings.ListByVendorAsync(vendor.ItemId, 500, HttpContext.RequestAborted);
        var model = new VendorDashboardViewModel
        {
            Vendor = vendor,
            Earnings = [.. earnings],
            Payouts = [.. await _payouts.ListByVendorAsync(vendor.ItemId, 100, HttpContext.RequestAborted)],
            Totals = MarketplaceService.GetTotals(earnings),
            CanPayOut = _marketplace.CanPayOut && vendor.PayoutsEnabled && vendor.Status == VendorStatus.Active,
        };

        // The same dashboard the vendor sees on its own page.
        ViewData["Dashboard"] = await _shapeFactory.CreateAsync<VendorDashboardViewModel>("VendorDashboard", dashboard =>
        {
            dashboard.Vendor = model.Vendor;
            dashboard.Earnings = model.Earnings;
            dashboard.Payouts = model.Payouts;
            dashboard.Totals = model.Totals;
        });

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Release(string itemId, string orderId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        var released = await _marketplace.ReleaseOrderAsync(itemId, orderId, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(released > 0 ? H["What the vendor earned on the order was released."] : H["Nothing was held for that order."]);

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    [HttpPost]
    public async Task<IActionResult> PayOut(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketplacePermissions.ManageMarketplace))
        {
            return Forbid();
        }

        if (await _vendors.FindByIdAsync(itemId) is not { } vendor)
        {
            return NotFound();
        }

        var (paid, failures) = await _marketplace.PayOutAsync(vendor, HttpContext.RequestAborted);

        foreach (var failure in failures)
        {
            await _notifier.ErrorAsync(H["{0}", failure]);
        }

        if (failures.Count == 0)
        {
            await _notifier.SuccessAsync(paid > 0m ? H["The vendor was paid out."] : H["Nothing was ready to pay out."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }
}
