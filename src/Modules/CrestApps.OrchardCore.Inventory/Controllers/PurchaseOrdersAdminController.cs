using CrestApps.Core;
using CrestApps.OrchardCore.Core.AdminLists;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Controllers;

/// <summary>
/// Commerce › Purchase Orders: stock ordered from suppliers, and received at a location when it arrives.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
public sealed class PurchaseOrdersAdminController : Controller
{
    private readonly IPurchaseOrderStore _orders;
    private readonly PurchaseOrderEditor _orderEditor;
    private readonly PurchaseOrderReceiver _receiver;
    private readonly IAuthorizationService _authorizationService;
    private readonly AdminListShapes _lists;
    private readonly ModelEditor<PurchaseOrderEditViewModel> _editor;
    private readonly INotifier _notifier;
    private readonly ISession _session;
    private readonly PurchaseOrderOrdering _ordering;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public PurchaseOrdersAdminController(
        IPurchaseOrderStore orders,
        PurchaseOrderEditor orderEditor,
        PurchaseOrderReceiver receiver,
        PurchaseOrderOrdering ordering,
        IAuthorizationService authorizationService,
        AdminListShapes lists,
        ModelEditor<PurchaseOrderEditViewModel> editor,
        INotifier notifier,
        ISession session,
        IStringLocalizer<PurchaseOrdersAdminController> stringLocalizer,
        IHtmlLocalizer<PurchaseOrdersAdminController> htmlLocalizer)
    {
        _orders = orders;
        _orderEditor = orderEditor;
        _receiver = receiver;
        _ordering = ordering;
        _authorizationService = authorizationService;
        _lists = lists;
        _editor = editor;
        _notifier = notifier;
        _session = session;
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

        var pager = _lists.CreatePager(pagerParameters);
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

        var pagerShape = await _lists.PagerAsync(pager, count, routeData);

        return View(new PurchaseOrderIndexViewModel
        {
            Options = options,
            CanManage = await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory),
            List = new AdminListContext<PurchaseOrder>
            {
                Source = orders,
                Pager = pagerShape,
                ToolbarActions = await _lists.FiltersAsync("PurchaseOrders", "purchase-orders-filter", new AdminListFilter("Options.Show", options.Filters, S["Show"], S["Show"])),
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

        model.Editor = await _editor.BuildAsync(model, isNew: true);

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

        var order = await _orderEditor.NewAsync(User, HttpContext.RequestAborted);

        var dateGiven = model.ExpectedDate is not null;

        await _orderEditor.ApplyDetailsAsync(order, model, ModelState, HttpContext.RequestAborted);

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, order: null);

            // The editor shows the lists PopulateAsync fills, so it is built once they are there.
            model.Editor = await _editor.UpdateAsync(model, isNew: true);

            return View(model);
        }

        if (model.StartWithLowStock)
        {
            await _orderEditor.AddLowStockAsync(order, dateGiven, HttpContext.RequestAborted);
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

        model.Editor = await _editor.BuildAsync(model, isNew: false);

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

        await _orderEditor.ApplyDetailsAsync(order, model, ModelState, HttpContext.RequestAborted);
        await _orderEditor.ApplyLinesAsync(order, model, ModelState, HttpContext.RequestAborted);

        // An ordered order is ordered on its supplier, currency and costs: changing them asks again, and goes back for
        // approval when a policy wants one.
        var outcome = ModelState.IsValid
            ? await _ordering.TermsChangedAsync(order, terms, User, HttpContext.RequestAborted)
            : PurchaseOrderOrderingOutcome.Unchanged;

        _orderEditor.AddError(order, outcome, ModelState);

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, order, keepPosted: true);

            // The editor shows the lists PopulateAsync fills, so it is built once they are there.
            model.Editor = await _editor.UpdateAsync(model, isNew: false);

            return View(model);
        }

        await _orderEditor.SaveAsync(order, HttpContext.RequestAborted);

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

        var location = await _orderEditor.LocationNameAsync(order);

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

    private async Task PopulateAsync(PurchaseOrderEditViewModel model, PurchaseOrder order, bool keepPosted = false)
    {
        await _orderEditor.PopulateAsync(model, order, keepPosted, HttpContext.RequestAborted);

        model.CanManage = await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory);
        model.SearchEndpoint = Url.RouteUrl(StockItemSearchEndpoints.RouteName);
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
