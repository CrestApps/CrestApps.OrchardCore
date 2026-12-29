using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Controllers;

/// <summary>
/// Commerce › Purchase Orders: stock ordered from suppliers, and received at a location when it arrives.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
public sealed class PurchaseOrdersAdminController : Controller
{
    private readonly IPurchaseOrderStore _orders;
    private readonly IStockItemStore _items;
    private readonly IInventoryLocationService _locations;
    private readonly PurchaseOrderReceiver _receiver;
    private readonly IProductCurrencyProvider _currencyProvider;
    private readonly ISiteService _siteService;
    private readonly INumberSequence _numberSequence;
    private readonly IClock _clock;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly IDisplayManager<PurchaseOrderEditViewModel> _editorDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;
    private readonly ISession _session;
    private readonly PagerOptions _pagerOptions;
    private readonly ISupplierDirectory _suppliers;
    private readonly PurchaseOrderOrdering _ordering;
    private readonly ISupplierPriceService _prices;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public PurchaseOrdersAdminController(
        IPurchaseOrderStore orders,
        IStockItemStore items,
        IInventoryLocationService locations,
        PurchaseOrderReceiver receiver,
        PurchaseOrderOrdering ordering,
        IProductCurrencyProvider currencyProvider,
        ISiteService siteService,
        INumberSequence numberSequence,
        IClock clock,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        IDisplayManager<PurchaseOrderEditViewModel> editorDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        ISession session,
        IOptions<PagerOptions> pagerOptions,
        IStringLocalizer<PurchaseOrdersAdminController> stringLocalizer,
        IHtmlLocalizer<PurchaseOrdersAdminController> htmlLocalizer,
        ISupplierDirectory suppliers = null,
        ISupplierPriceService prices = null)
    {
        _orders = orders;
        _items = items;
        _locations = locations;
        _receiver = receiver;
        _ordering = ordering;
        _currencyProvider = currencyProvider;
        _siteService = siteService;
        _numberSequence = numberSequence;
        _clock = clock;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _editorDisplayManager = editorDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        _session = session;
        _pagerOptions = pagerOptions.Value;

        // Registered when the Accounts feature is on: a supplier can then be an account with a supplier part.
        _suppliers = suppliers;
        _prices = prices;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [Admin("purchase-orders", "PurchaseOrdersIndex")]
    public async Task<IActionResult> Index(PurchaseOrderIndexOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        options ??= new PurchaseOrderIndexOptions();

        var pager = new Pager(pagerParameters, _pagerOptions);
        var query = new PurchaseOrderQuery { Search = options.Search };

        if (string.Equals(options.Show, "all", StringComparison.OrdinalIgnoreCase))
        {
            query.All = true;
        }
        else if (Enum.TryParse<PurchaseOrderStatus>(options.Show, ignoreCase: true, out var status))
        {
            query.Status = status;
        }

        var (count, orders) = await _orders.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        options.Filters =
        [
            new SelectListItem(S["Open"], string.Empty, string.IsNullOrEmpty(options.Show)),
            new SelectListItem(S["Drafts"], nameof(PurchaseOrderStatus.Draft), options.Show == nameof(PurchaseOrderStatus.Draft)),
            new SelectListItem(S["Waiting for approval"], nameof(PurchaseOrderStatus.PendingApproval), options.Show == nameof(PurchaseOrderStatus.PendingApproval)),
            new SelectListItem(S["Ordered"], nameof(PurchaseOrderStatus.Ordered), options.Show == nameof(PurchaseOrderStatus.Ordered)),
            new SelectListItem(S["Partly received"], nameof(PurchaseOrderStatus.PartiallyReceived), options.Show == nameof(PurchaseOrderStatus.PartiallyReceived)),
            new SelectListItem(S["Received"], nameof(PurchaseOrderStatus.Received), options.Show == nameof(PurchaseOrderStatus.Received)),
            new SelectListItem(S["Canceled"], nameof(PurchaseOrderStatus.Canceled), options.Show == nameof(PurchaseOrderStatus.Canceled)),
            new SelectListItem(S["All"], "all", options.Show == "all"),
        ];

        var routeData = new RouteData();

        foreach (var (key, value) in FilterRouteValues(options, null))
        {
            routeData.Values.TryAdd(key, value);
        }

        var pagerShape = await _shapeFactory.PagerAsync(pager, count, routeData);

        return View(new PurchaseOrderIndexViewModel
        {
            Options = options,
            CanManage = await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory),
            List = new AdminListContext<PurchaseOrder>
            {
                Source = orders,
                Pager = pagerShape,
                ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync("PurchaseOrders", "purchase-orders-filter", new AdminListFilter("Options.Show", options.Filters, S["Show"], S["Show"])),
            },
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("purchase-orders", "PurchaseOrdersIndex")]
    public async Task<IActionResult> IndexFilterPost(PurchaseOrderIndexOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), FilterRouteValues(options, pagerParameters));
    }

    [Admin("purchase-orders/create", "PurchaseOrdersCreate")]
    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var model = new PurchaseOrderEditViewModel { StartWithLowStock = true };

        await PopulateAsync(model, order: null);

        model.Editor = await _editorDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("purchase-orders/create", "PurchaseOrdersCreate")]
    public async Task<IActionResult> CreatePost(PurchaseOrderEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var now = _clock.UtcNow;
        var order = new PurchaseOrder
        {
            ItemId = UniqueId.GenerateId(),
            Number = await PurchaseOrderRules.NewNumberAsync(_numberSequence, now, HttpContext.RequestAborted),
            Status = PurchaseOrderStatus.Draft,
            CreatedUtc = now,
            ModifiedUtc = now,
            OwnerId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Author = User.Identity?.Name,
        };

        var dateGiven = model.ExpectedDate is not null;

        await ApplyDetailsAsync(order, model);

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, order: null);

            // The editor shows the lists PopulateAsync fills, so it is built once they are there.
            model.Editor = await _editorDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

            return View(model);
        }

        if (model.StartWithLowStock)
        {
            order.Lines = await PurchaseOrderRules.LowStockLinesAsync(_items, order.LocationId, HttpContext.RequestAborted);

            // The lines start at the supplier's prices, and the stock is expected after the longest lead time.
            if (_prices is not null)
            {
                var pricing = await _prices.PriceOrderAsync(order, cancellationToken: HttpContext.RequestAborted);

                if (!dateGiven && pricing.LeadTimeDays is { } days)
                {
                    order.ExpectedUtc = DateTime.SpecifyKind(_clock.UtcNow.Date.AddDays(days).AddHours(12), DateTimeKind.Utc);
                }
            }
        }

        await _orders.CreateAsync(order, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(order.Lines.Count > 0
            ? H["Purchase order {0} started with the {1} items that are low on stock. Check the quantities, then mark it ordered.", order.Number, order.Lines.Count]
            : H["Purchase order {0} started. Add the items to order.", order.Number]);

        return RedirectToAction(nameof(Edit), new { purchaseOrderId = order.ItemId });
    }

    [Admin("purchase-orders/{purchaseOrderId}", "PurchaseOrdersEdit")]
    public async Task<IActionResult> Edit(string purchaseOrderId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        var model = new PurchaseOrderEditViewModel();

        await PopulateAsync(model, order);

        model.Editor = await _editorDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("purchase-orders/{purchaseOrderId}", "PurchaseOrdersEdit")]
    public async Task<IActionResult> EditPost(string purchaseOrderId, PurchaseOrderEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        if (!PurchaseOrderRules.CanChange(order))
        {
            await _notifier.WarningAsync(H["A purchase order that's received or canceled can't be changed."]);

            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        var terms = PurchaseOrderTerms.Of(order);

        await ApplyDetailsAsync(order, model);
        await ApplyLinesAsync(order, model);

        // An ordered order is ordered on its supplier, currency and costs: changing them asks again, and goes back for
        // approval when a policy wants one.
        var outcome = ModelState.IsValid
            ? await _ordering.TermsChangedAsync(order, terms, User, HttpContext.RequestAborted)
            : PurchaseOrderOrderingOutcome.Unchanged;

        if (outcome == PurchaseOrderOrderingOutcome.RefusedWhilePending)
        {
            ModelState.AddModelError(string.Empty, S["This purchase order is waiting for approval: its supplier, currency and costs can't change until it's decided."]);
        }
        else if (outcome == PurchaseOrderOrderingOutcome.RefusedAfterReceipt)
        {
            ModelState.AddModelError(string.Empty, S["This change needs an approval, but stock has already arrived for this purchase order. Cancel the rest and start another order instead."]);
        }
        else if (outcome == PurchaseOrderOrderingOutcome.UnknownCurrency)
        {
            ModelState.AddModelError(nameof(PurchaseOrderEditViewModel.Currency), S["{0} is not one of the site's currencies. Choose another one.", order.Currency]);
        }

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, order, keepPosted: true);

            // The editor shows the lists PopulateAsync fills, so it is built once they are there.
            model.Editor = await _editorDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

            return View(model);
        }

        order.ModifiedUtc = _clock.UtcNow;
        await _orders.UpdateAsync(order, HttpContext.RequestAborted);

        if (outcome == PurchaseOrderOrderingOutcome.PendingApproval)
        {
            await _notifier.InformationAsync(H["Purchase order {0} saved. It changed after it was ordered, so it needs approval again; it's ordered once approved.", order.Number]);
        }
        else
        {
            await _notifier.SuccessAsync(H["Purchase order {0} saved.", order.Number]);
        }

        return RedirectToAction(nameof(Edit), new { purchaseOrderId });
    }

    [HttpPost]
    [Admin("purchase-orders/{purchaseOrderId}/ordered", "PurchaseOrdersMarkOrdered")]
    public async Task<IActionResult> MarkOrdered(string purchaseOrderId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        switch (await _ordering.MarkOrderedAsync(order, User, HttpContext.RequestAborted))
        {
            case PurchaseOrderOrderingOutcome.NoLines:
                await _notifier.WarningAsync(H["Add the items to order first."]);

                return RedirectToAction(nameof(Edit), new { purchaseOrderId });
            case PurchaseOrderOrderingOutcome.NotDraft:
                await _notifier.WarningAsync(H["This purchase order was already ordered."]);

                return RedirectToAction(nameof(Edit), new { purchaseOrderId });
            case PurchaseOrderOrderingOutcome.UnknownCurrency:
                await _notifier.WarningAsync(H["Purchase order {0} is in {1}, which is not one of the site's currencies. Choose another currency, save it and mark it ordered again.", order.Number, order.Currency]);

                return RedirectToAction(nameof(Edit), new { purchaseOrderId });
            case PurchaseOrderOrderingOutcome.PendingApproval:
                await _notifier.InformationAsync(H["Purchase order {0} needs approval before it's ordered. It's ordered once approved.", order.Number]);

                return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        await _notifier.SuccessAsync(H["Purchase order {0} is marked ordered. Receive its items here when they arrive.", order.Number]);

        return RedirectToAction(nameof(Edit), new { purchaseOrderId });
    }

    [HttpPost]
    [Admin("purchase-orders/{purchaseOrderId}/receive", "PurchaseOrdersReceive")]
    public async Task<IActionResult> Receive(string purchaseOrderId, PurchaseOrderEditViewModel model, bool all = false)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        var posted = (model?.Lines ?? []).Where(line => !string.IsNullOrEmpty(line?.LineId)).GroupBy(line => line.LineId).ToDictionary(group => group.Key, group => group.First());
        var receipt = all
            ? order.Lines.Select(line => Receipt(line.LineId, line.Outstanding, posted.GetValueOrDefault(line.LineId))).ToArray()
            : posted.Values.Where(line => line.Receive > 0).Select(line => Receipt(line.LineId, Math.Min(PurchaseOrderRules.MaxQuantity, line.Receive.Value), line)).ToArray();

        // Serialized and lot-tracked items arrive with their serial numbers or lot; a receipt missing them is refused whole.
        var result = await _receiver.ReceiveAsync(order, receipt, StockActor.ForUser(User), HttpContext.RequestAborted);

        if (result.Refused)
        {
            await _session.CancelAsync();

            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(new LocalizedHtmlString(error, "{0}", false, error));
            }

            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        var received = result.Received;

        if (received == 0)
        {
            await _notifier.WarningAsync(order.CanReceive ? H["Enter how many of each item arrived."] : H["Stock can be received once the purchase order is marked ordered."]);

            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        try
        {
            await _session.SaveChangesAsync(HttpContext.RequestAborted);
        }
        catch (ConcurrencyException)
        {
            await _notifier.ErrorAsync(H["The stock changed while you were receiving it. Nothing was recorded; try again."]);

            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        var location = (await _locations.GetLocationsAsync()).FirstOrDefault(entry => entry.LocationId == order.LocationId)?.Name ?? order.LocationId;

        await _notifier.SuccessAsync(order.Status == PurchaseOrderStatus.Received
            ? H["Received {0} at {1}. Purchase order {2} is complete.", received, location, order.Number]
            : H["Received {0} at {1}. {2} still to come.", received, location, order.Ordered - order.Received]);

        return RedirectToAction(nameof(Edit), new { purchaseOrderId });
    }

    [HttpPost]
    [Admin("purchase-orders/{purchaseOrderId}/cancel", "PurchaseOrdersCancel")]
    public async Task<IActionResult> Cancel(string purchaseOrderId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        // What was already received stays in stock; only what's still to come is canceled, and its requisition lines are
        // to order again.
        if (!await _ordering.CancelAsync(order, HttpContext.RequestAborted))
        {
            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        await _notifier.SuccessAsync(H["Purchase order {0} is canceled.", order.Number]);

        return RedirectToAction(nameof(Edit), new { purchaseOrderId });
    }

    [HttpPost]
    [Admin("purchase-orders/{purchaseOrderId}/delete", "PurchaseOrdersDelete")]
    public async Task<IActionResult> Delete(string purchaseOrderId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var order = await FindAsync(purchaseOrderId);

        if (order is null)
        {
            return NotFound();
        }

        // An order that was sent to a supplier is a record of it: it can be canceled, not deleted.
        if (!await _ordering.DeleteAsync(order, HttpContext.RequestAborted))
        {
            await _notifier.WarningAsync(H["Only a draft can be deleted. Cancel the purchase order instead."]);

            return RedirectToAction(nameof(Edit), new { purchaseOrderId });
        }

        await _notifier.SuccessAsync(H["Draft {0} deleted.", order.Number]);

        return RedirectToAction(nameof(Index));
    }

    private static PurchaseOrderReceiptLine Receipt(string lineId, int quantity, PurchaseOrderLineViewModel posted)
        => new()
        {
            LineId = lineId,
            Quantity = quantity,
            SerialNumbers = SerialNumberText.Split(posted?.SerialNumbers),
            LotNumber = posted?.LotNumber,
            LotExpiresOn = posted?.LotExpiresOn is { } expires ? DateOnly.FromDateTime(expires) : null,
        };

    private async Task<PurchaseOrder> FindAsync(string purchaseOrderId)
        => string.IsNullOrEmpty(purchaseOrderId) ? null : await _orders.FindByIdAsync(purchaseOrderId, HttpContext.RequestAborted);

    private async Task ApplyDetailsAsync(PurchaseOrder order, PurchaseOrderEditViewModel model)
    {
        var supplierAccountGiven = await ApplySupplierAccountAsync(order, model);

        var supplierGiven = PurchaseOrderRules.ApplyDetails(order, new PurchaseOrderDetails
        {
            Supplier = model.Supplier,
            SupplierEmail = model.SupplierEmail,
            LocationId = model.LocationId,
            Currency = model.Currency,
            ExpectedDate = model.ExpectedDate,
            Note = model.Note,
        }, await _locations.GetLocationsAsync());

        if (!supplierGiven && supplierAccountGiven)
        {
            ModelState.AddModelError(nameof(model.Supplier), S["Enter who the stock is ordered from."]);
        }
    }

    // A supplier account fills in the supplier's name, and its order e-mail when none is given. Returns false when the
    // account given is not a supplier, whose error is already added.
    private async Task<bool> ApplySupplierAccountAsync(PurchaseOrder order, PurchaseOrderEditViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.SupplierAccountId))
        {
            order.SupplierAccountId = null;

            return true;
        }

        var supplier = _suppliers is null ? null : await _suppliers.FindAsync(model.SupplierAccountId, HttpContext.RequestAborted);

        if (supplier is null)
        {
            ModelState.AddModelError(nameof(model.SupplierAccountId), S["The account chosen is not a supplier."]);

            return false;
        }

        order.SupplierAccountId = supplier.AccountId;
        model.Supplier = supplier.Name;

        if (string.IsNullOrWhiteSpace(model.SupplierEmail))
        {
            model.SupplierEmail = supplier.OrderEmail;
        }

        // A new order expects its stock after the supplier's lead time, unless a date is given.
        if (order.Status == PurchaseOrderStatus.Draft && order.Lines.Count == 0 && model.ExpectedDate is null && supplier.LeadTimeDays is { } days)
        {
            model.ExpectedDate = _clock.UtcNow.Date.AddDays(days);
        }

        return true;
    }

    private async Task ApplyLinesAsync(PurchaseOrder order, PurchaseOrderEditViewModel model)
    {
        var before = SupplierPricing.Snapshot(order);
        var problems = await PurchaseOrderRules.ApplyLinesAsync(
            order,
            (model.Lines ?? []).Where(posted => posted is not null).Select(posted => new PurchaseOrderLineChange(posted.LineId, posted.Ordered, posted.UnitCost, posted.Remove)),
            model.AddStockItemIds,
            _items,
            HttpContext.RequestAborted);

        foreach (var problem in problems)
        {
            ModelState.AddModelError(nameof(model.Lines), problem.Kind == PurchaseOrderLineProblemKind.Quantity
                ? S["Enter how many of {0} to order, or remove it.", problem.Line.Title]
                : S["A cost can't be negative."]);
        }

        // An item added starts at the supplier's price, and a quantity change follows the price list while the cost is
        // still the list's; a cost the buyer typed is kept.
        if (_prices is not null && problems.Count == 0)
        {
            await _prices.PriceOrderAsync(order, before, HttpContext.RequestAborted);
        }
    }

    private async Task PopulateAsync(PurchaseOrderEditViewModel model, PurchaseOrder order, bool keepPosted = false)
    {
        var locations = await _locations.GetLocationsAsync();
        var currencies = await _currencyProvider.GetCurrenciesAsync(HttpContext.RequestAborted);

        if (order is not null && !keepPosted)
        {
            model.PurchaseOrderId = order.ItemId;
            model.Supplier = order.Supplier;
            model.SupplierAccountId = order.SupplierAccountId;
            model.SupplierEmail = order.SupplierEmail;
            model.LocationId = order.LocationId;
            model.Currency = order.Currency;
            model.ExpectedDate = order.ExpectedUtc?.Date;
            model.Note = order.Note;
        }

        model.Order = order;
        model.PurchaseOrderId ??= order?.ItemId;
        model.LocationId ??= locations[0].LocationId;
        model.Currency ??= await PurchaseCurrencyDefaults.GetAsync(_siteService, currencies);
        model.Locations = locations.Select(location => new SelectListItem(location.Name, location.LocationId, location.LocationId == model.LocationId)).ToArray();
        model.LocationName = locations.FirstOrDefault(location => location.LocationId == (order?.LocationId ?? model.LocationId))?.Name ?? order?.LocationId;
        model.Currencies = currencies.ToSelectList(model.Currency) ?? [];
        model.Suppliers = await _orders.ListSuppliersAsync(HttpContext.RequestAborted);
        model.SupplierAccounts = _suppliers is null
            ? []
            : (await _suppliers.ListAsync(HttpContext.RequestAborted)).Select(supplier => new SelectListItem(supplier.Name, supplier.AccountId, supplier.AccountId == model.SupplierAccountId)).ToArray();
        model.CanManage = await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory);
        model.SearchEndpoint = Url.RouteUrl(StockItemSearchEndpoints.RouteName);

        if (order?.CanReceive == true)
        {
            var tracking = new Dictionary<string, StockTracking>(StringComparer.Ordinal);

            foreach (var line in order.Lines.Where(line => line.Outstanding > 0))
            {
                if (await _items.FindByIdAsync(line.StockItemId, HttpContext.RequestAborted) is { Tracking: not StockTracking.None } item)
                {
                    tracking[line.LineId] = item.Tracking;
                }
            }

            model.LineTracking = tracking;
        }
    }

    private static RouteValueDictionary FilterRouteValues(PurchaseOrderIndexOptions options, PagerParameters pagerParameters)
    {
        var values = new RouteValueDictionary();

        if (!string.IsNullOrWhiteSpace(options?.Search))
        {
            values["Options.Search"] = options.Search;
        }

        if (!string.IsNullOrWhiteSpace(options?.Show))
        {
            values["Options.Show"] = options.Show;
        }

        if (pagerParameters?.PageSize is { } pageSize)
        {
            values["pageSize"] = pageSize;
        }

        return values;
    }
}
