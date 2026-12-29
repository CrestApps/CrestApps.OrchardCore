using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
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
/// Commerce › Requisitions: requests to buy stock for a demand, turned into purchase orders by supplier, and delivered
/// for the demand once they arrive.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
public sealed class PurchaseRequisitionsAdminController : Controller
{
    private const string TicketKind = "Ticket";
    private const string AccountSearchRouteName = "CrestApps.Accounts.Search";

    private readonly PurchaseRequisitionManager _requisitions;
    private readonly PurchaseRequisitionStore _store;
    private readonly IPurchaseRequisitionService _service;
    private readonly IPurchaseRequisitionAccessService _access;
    private readonly IStockItemStore _items;
    private readonly IInventoryLocationService _locations;
    private readonly IProductCurrencyProvider _currencyProvider;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly IDisplayManager<PurchaseRequisitionEditViewModel> _editorDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IContentManager _contentManager;
    private readonly INotifier _notifier;
    private readonly ISession _session;
    private readonly PagerOptions _pagerOptions;
    private readonly ISupplierDirectory _suppliers;
    private readonly IPurchaseRequisitionDelivery _delivery;
    private readonly IRecordDirectory _recordDirectory;
    private readonly ISupplierPriceService _prices;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public PurchaseRequisitionsAdminController(
        PurchaseRequisitionManager requisitions,
        PurchaseRequisitionStore store,
        IPurchaseRequisitionService service,
        IPurchaseRequisitionAccessService access,
        IStockItemStore items,
        IInventoryLocationService locations,
        IProductCurrencyProvider currencyProvider,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        IDisplayManager<PurchaseRequisitionEditViewModel> editorDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IContentManager contentManager,
        INotifier notifier,
        ISession session,
        IOptions<PagerOptions> pagerOptions,
        IStringLocalizer<PurchaseRequisitionsAdminController> stringLocalizer,
        IHtmlLocalizer<PurchaseRequisitionsAdminController> htmlLocalizer,
        ISupplierDirectory suppliers = null,
        IPurchaseRequisitionDelivery delivery = null,
        IRecordDirectory recordDirectory = null,
        ISupplierPriceService prices = null)
    {
        _requisitions = requisitions;
        _store = store;
        _service = service;
        _access = access;
        _items = items;
        _locations = locations;
        _currencyProvider = currencyProvider;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _editorDisplayManager = editorDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _contentManager = contentManager;
        _notifier = notifier;
        _session = session;
        _pagerOptions = pagerOptions.Value;
        _suppliers = suppliers;
        _delivery = delivery;
        _recordDirectory = recordDirectory;
        _prices = prices;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [Admin("requisitions", "PurchaseRequisitionsIndex")]
    public async Task<IActionResult> Index(PurchaseRequisitionIndexOptions options, PagerParameters pagerParameters)
    {
        if (await _access.ApplyScopeAsync(User) is not { } scope)
        {
            return Forbid();
        }

        options ??= new PurchaseRequisitionIndexOptions();

        var pager = new Pager(pagerParameters, _pagerOptions);
        var query = new PurchaseRequisitionQuery { Search = options.Search };

        if (string.Equals(options.Show, "all", StringComparison.OrdinalIgnoreCase))
        {
            query.All = true;
        }
        else if (Enum.TryParse<PurchaseRequisitionStatus>(options.Show, ignoreCase: true, out var status))
        {
            query.Status = status;
        }

        var (count, requisitions) = await _store.PageAsync(query, scope, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        options.Filters =
        [
            new SelectListItem(S["Open"], string.Empty, string.IsNullOrEmpty(options.Show)),
            new SelectListItem(S["Drafts"], nameof(PurchaseRequisitionStatus.Draft), options.Show == nameof(PurchaseRequisitionStatus.Draft)),
            new SelectListItem(S["Submitted"], nameof(PurchaseRequisitionStatus.Submitted), options.Show == nameof(PurchaseRequisitionStatus.Submitted)),
            new SelectListItem(S["Ordered"], nameof(PurchaseRequisitionStatus.Ordered), options.Show == nameof(PurchaseRequisitionStatus.Ordered)),
            new SelectListItem(S["Received"], nameof(PurchaseRequisitionStatus.Received), options.Show == nameof(PurchaseRequisitionStatus.Received)),
            new SelectListItem(S["Delivered"], nameof(PurchaseRequisitionStatus.Delivered), options.Show == nameof(PurchaseRequisitionStatus.Delivered)),
            new SelectListItem(S["Canceled"], nameof(PurchaseRequisitionStatus.Canceled), options.Show == nameof(PurchaseRequisitionStatus.Canceled)),
            new SelectListItem(S["All"], "all", options.Show == "all"),
        ];

        var routeData = new RouteData();

        foreach (var (key, value) in FilterRouteValues(options, null))
        {
            routeData.Values.TryAdd(key, value);
        }

        var canManage = await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions);

        return View(new PurchaseRequisitionIndexViewModel
        {
            Options = options,
            CanRequest = await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.RequestPurchases),
            CanManage = canManage,
            SubmittedCount = canManage ? (await _store.ListByStatusAsync(PurchaseRequisitionStatus.Submitted, 500, HttpContext.RequestAborted)).Count : 0,
            List = new AdminListContext<PurchaseRequisition>
            {
                Source = requisitions,
                Pager = await _shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync("PurchaseRequisitions", "purchase-requisitions-filter", new AdminListFilter("Options.Show", options.Filters, S["Show"], S["Show"])),
            },
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("requisitions", "PurchaseRequisitionsIndex")]
    public async Task<IActionResult> IndexFilterPost(PurchaseRequisitionIndexOptions options, PagerParameters pagerParameters)
    {
        if (await _access.ApplyScopeAsync(User) is null)
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), FilterRouteValues(options, pagerParameters));
    }

    [Admin("requisitions/create", "PurchaseRequisitionsCreate")]
    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.RequestPurchases))
        {
            return Forbid();
        }

        var model = new PurchaseRequisitionEditViewModel();

        await PopulateAsync(model, requisition: null);
        model.Editor = await _editorDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("requisitions/create", "PurchaseRequisitionsCreate")]
    public async Task<IActionResult> CreatePost(PurchaseRequisitionEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.RequestPurchases))
        {
            return Forbid();
        }

        var requisition = await _requisitions.NewAsync(cancellationToken: HttpContext.RequestAborted);

        requisition.OwnerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        requisition.Author = User.Identity?.Name;
        requisition.Status = PurchaseRequisitionStatus.Draft;

        await ApplyAsync(requisition, model, canManage: await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions));
        await ValidateAsync(requisition);

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, requisition: null);
            model.Editor = await _editorDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

            return View(model);
        }

        await _requisitions.CreateAsync(requisition, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["Requisition {0} started. Add what to buy, then submit it to purchasing.", requisition.Number]);

        return RedirectToAction(nameof(Edit), new { requisitionId = requisition.ItemId });
    }

    [Admin("requisitions/{requisitionId}", "PurchaseRequisitionsEdit")]
    public async Task<IActionResult> Edit(string requisitionId)
    {
        var requisition = await FindAsync(requisitionId);

        if (requisition is null)
        {
            return NotFound();
        }

        if (!await _access.CanViewAsync(User, requisition))
        {
            return Forbid();
        }

        var model = new PurchaseRequisitionEditViewModel();

        await PopulateAsync(model, requisition);
        model.Editor = await _editorDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("requisitions/{requisitionId}", "PurchaseRequisitionsEdit")]
    public async Task<IActionResult> EditPost(string requisitionId, PurchaseRequisitionEditViewModel model)
    {
        var requisition = await FindAsync(requisitionId);

        if (requisition is null)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, requisition))
        {
            return Forbid();
        }

        await ApplyAsync(requisition, model, canManage: await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions));
        await ValidateAsync(requisition);

        if (!ModelState.IsValid)
        {
            await PopulateAsync(model, requisition, keepPosted: true);
            model.Editor = await _editorDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

            return View(model);
        }

        await _requisitions.UpdateAsync(requisition, cancellationToken: HttpContext.RequestAborted);

        if (await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Requisition {0} saved.", requisition.Number]);
        }

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/submit", "PurchaseRequisitionsSubmit")]
    public async Task<IActionResult> Submit(string requisitionId, PurchaseRequisitionEditViewModel model)
    {
        if (await FindAsync(requisitionId) is not { } requisition)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, requisition))
        {
            return Forbid();
        }

        // The form's lines as posted are saved first, so quantities changed and not yet saved are submitted too.
        if (!await SavePostedAsync(requisitionId, model, canManage: await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions)))
        {
            return RedirectToAction(nameof(Edit), new { requisitionId });
        }

        var result = await _service.SubmitAsync(requisitionId, HttpContext.RequestAborted);

        if (await ReportAsync(result.Errors) && await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Requisition {0} is submitted to purchasing.", requisition.Number]);
        }

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/order", "PurchaseRequisitionsOrder")]
    public async Task<IActionResult> Order(string requisitionId, PurchaseRequisitionEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions) ||
            !await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        if (!await SavePostedAsync(requisitionId, model))
        {
            return RedirectToAction(nameof(Edit), new { requisitionId });
        }

        await OrderAsync([requisitionId]);

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/hold", "PurchaseRequisitionsHold")]
    public async Task<IActionResult> Hold(string requisitionId, PurchaseRequisitionEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions))
        {
            return Forbid();
        }

        if (await FindAsync(requisitionId) is not { } requisition)
        {
            return NotFound();
        }

        if (!await SavePostedAsync(requisitionId, model))
        {
            return RedirectToAction(nameof(Edit), new { requisitionId });
        }

        var result = await _service.ReserveFromStockAsync(requisitionId, HttpContext.RequestAborted);

        if (await ReportAsync(result.Errors) && await CommitAsync())
        {
            await _notifier.SuccessAsync(H["What was in stock is held for requisition {0}.", requisition.Number]);
        }

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions-order-submitted", "PurchaseRequisitionsOrderSubmitted")]
    public async Task<IActionResult> OrderSubmitted()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions) ||
            !await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        var submitted = await _store.ListByStatusAsync(PurchaseRequisitionStatus.Submitted, 500, HttpContext.RequestAborted);

        if (submitted.Count == 0)
        {
            await _notifier.InformationAsync(H["No requisition waits to be ordered."]);
        }
        else
        {
            await OrderAsync([.. submitted.Select(requisition => requisition.ItemId)]);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/deliver", "PurchaseRequisitionsDeliver")]
    public async Task<IActionResult> Deliver(string requisitionId, PurchaseRequisitionEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions))
        {
            return Forbid();
        }

        if (await FindAsync(requisitionId) is not { } requisition)
        {
            return NotFound();
        }

        if (_delivery is null)
        {
            return NotFound();
        }

        var serials = (model?.Lines ?? [])
            .Where(line => !string.IsNullOrEmpty(line?.LineId))
            .ToDictionary(line => line.LineId, line => (IReadOnlyList<string>)SerialNumberText.Split(line.SerialNumbers), StringComparer.Ordinal);
        var result = await _delivery.DeliverAsync(requisitionId, serials, StockActor.ForUser(User), HttpContext.RequestAborted);

        if (await ReportAsync(result.Errors) && await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Delivered {0} units for requisition {1}.", result.Delivered, requisition.Number]);
        }

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/cancel", "PurchaseRequisitionsCancel")]
    public async Task<IActionResult> Cancel(string requisitionId)
    {
        if (await FindAsync(requisitionId) is not { } requisition)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, requisition))
        {
            return Forbid();
        }

        var result = await _service.CancelAsync(requisitionId, S["Canceled by {0}.", User.Identity?.Name ?? string.Empty], HttpContext.RequestAborted);

        if (await ReportAsync(result.Errors) && await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Requisition {0} is canceled.", requisition.Number]);
        }

        return RedirectToAction(nameof(Edit), new { requisitionId });
    }

    [HttpPost]
    [Admin("requisitions/{requisitionId}/delete", "PurchaseRequisitionsDelete")]
    public async Task<IActionResult> Delete(string requisitionId)
    {
        if (await FindAsync(requisitionId) is not { } requisition)
        {
            return NotFound();
        }

        if (!await _access.CanEditAsync(User, requisition))
        {
            return Forbid();
        }

        // Once sent to purchasing a requisition is a record of the request: it can be canceled, not deleted.
        if (!requisition.IsDraft)
        {
            await _notifier.WarningAsync(H["Only a draft can be deleted. Cancel the requisition instead."]);

            return RedirectToAction(nameof(Edit), new { requisitionId });
        }

        await _requisitions.DeleteAsync(requisition, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["Draft {0} deleted.", requisition.Number]);

        return RedirectToAction(nameof(Index));
    }

    // The buttons that order or hold stock post the editor too: what was changed on the page is applied first.
    private async Task<bool> SavePostedAsync(string requisitionId, PurchaseRequisitionEditViewModel model, bool canManage = true)
    {
        if (model?.Lines is not { Count: > 0 } || await FindAsync(requisitionId) is not { } requisition || !await _access.CanEditAsync(User, requisition))
        {
            return true;
        }

        await ApplyAsync(requisition, model, canManage);

        var validation = await _requisitions.ValidateAsync(requisition, HttpContext.RequestAborted);

        if (!validation.Succeeded)
        {
            await _session.CancelAsync();
            await ReportAsync([.. validation.Errors.Select(error => error.ErrorMessage)]);

            return false;
        }

        await _requisitions.UpdateAsync(requisition, cancellationToken: HttpContext.RequestAborted);

        return true;
    }

    private async Task OrderAsync(IReadOnlyCollection<string> requisitionIds)
    {
        var result = await _service.CreatePurchaseOrdersAsync(requisitionIds, StockActor.ForUser(User), HttpContext.RequestAborted);

        foreach (var error in result.Errors)
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(error, "{0}", false, error));
        }

        if (result.PurchaseOrders.Count > 0 && await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Started {0} purchase orders: {1}. Check them, then mark them ordered.", result.PurchaseOrders.Count, string.Join(", ", result.PurchaseOrders.Select(order => order.Number))]);
        }
        else if (result.PurchaseOrders.Count == 0 && result.Errors.Count == 0)
        {
            await _notifier.InformationAsync(H["Nothing is left to order."]);
        }
    }

    private async Task<bool> ReportAsync(IReadOnlyList<string> errors)
    {
        foreach (var error in errors ?? [])
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(error, "{0}", false, error));
        }

        return errors is not { Count: > 0 };
    }

    // Requisitions and purchase orders are concurrency-checked: a change racing another one is refused here.
    private async Task<bool> CommitAsync()
    {
        try
        {
            await _session.SaveChangesAsync(HttpContext.RequestAborted);

            return true;
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();
            await _notifier.ErrorAsync(H["The requisition changed while you were working on it. Nothing was saved; try again."]);

            return false;
        }
    }

    private async Task<PurchaseRequisition> FindAsync(string requisitionId)
        => string.IsNullOrEmpty(requisitionId) ? null : await _requisitions.FindByIdAsync(requisitionId, HttpContext.RequestAborted);

    private async Task ValidateAsync(PurchaseRequisition requisition)
    {
        var result = await _requisitions.ValidateAsync(requisition, HttpContext.RequestAborted);

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(error.MemberNames.FirstOrDefault() ?? string.Empty, error.ErrorMessage);
        }
    }

    private async Task ApplyAsync(PurchaseRequisition requisition, PurchaseRequisitionEditViewModel model, bool canManage)
    {
        model ??= new PurchaseRequisitionEditViewModel();

        requisition.Title = model.Title;
        requisition.Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();
        requisition.NeededBy = model.NeededBy is { } neededBy ? DateOnly.FromDateTime(neededBy) : null;
        requisition.Currency = string.IsNullOrWhiteSpace(model.Currency) ? requisition.Currency : model.Currency.Trim().ToUpperInvariant();

        // Where the stock arrives can change until some of it is ordered.
        if (!requisition.Lines.Any(line => line.PurchaseOrderId is not null) && (await _locations.GetLocationsAsync()).Any(location => location.LocationId == model.LocationId))
        {
            requisition.LocationId = model.LocationId;
        }

        if (!string.IsNullOrWhiteSpace(model.AccountId))
        {
            requisition.AccountId = model.AccountId.Trim();
        }
        else if (string.IsNullOrEmpty(model.AccountId) && requisition.IsDraft)
        {
            requisition.AccountId = null;
        }

        // A ticket can be named as the demand of a requisition that has no other.
        if (requisition.Demand.IsEmpty || requisition.Demand.Kind == TicketKind)
        {
            requisition.Demand = RecordRef.TryParse(model.DemandTicket, out var ticket) && ticket.Kind == TicketKind ? ticket : default;
        }

        foreach (var posted in model.Lines ?? [])
        {
            if (posted is null || requisition.Lines.FirstOrDefault(line => line.LineId == posted.LineId) is not { } line)
            {
                continue;
            }

            var ordered = line.PurchaseOrderId is not null || line.FromStock > 0 || line.Delivered > 0;

            if (posted.Remove && !ordered)
            {
                requisition.Lines.Remove(line);

                continue;
            }

            if (!ordered && posted.Quantity is { } quantity)
            {
                line.Quantity = quantity;
            }

            if (!ordered && posted.UnitCost is { } cost)
            {
                line.UnitCost = cost;
            }

            if (canManage && line.PurchaseOrderId is null)
            {
                await ApplySupplierAsync(line, posted.SupplierAccountId, posted.Supplier);
            }
        }

        foreach (var stockItemId in (model.AddStockItemIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal))
        {
            if (requisition.Lines.Any(line => line.StockItemId == stockItemId && line.PurchaseOrderId is null) ||
                await _items.FindByIdAsync(stockItemId, HttpContext.RequestAborted) is not { Archived: false } item)
            {
                continue;
            }

            var line = new PurchaseRequisitionLine { LineId = UniqueId.GenerateId(), StockItemId = item.ItemId, Title = item.Title, Sku = item.Sku, Quantity = 1 };

            await ApplySupplierAsync(line, item.PreferredSupplierAccountId, null);

            // The line starts at its supplier's price; without a usual supplier, the one with the lowest valid price.
            if (_prices is not null)
            {
                await _prices.PriceRequisitionLineAsync(requisition, line, item, HttpContext.RequestAborted);
            }

            requisition.Lines.Add(line);
        }
    }

    private async Task ApplySupplierAsync(PurchaseRequisitionLine line, string supplierAccountId, string supplier)
    {
        if (!string.IsNullOrWhiteSpace(supplierAccountId) && _suppliers is not null && await _suppliers.FindAsync(supplierAccountId, HttpContext.RequestAborted) is { } account)
        {
            line.SupplierAccountId = account.AccountId;
            line.Supplier = account.Name;
        }
        else if (!string.IsNullOrWhiteSpace(supplier))
        {
            line.SupplierAccountId = null;
            line.Supplier = supplier.Trim();
        }
        else if (supplierAccountId is not null && supplier is not null)
        {
            line.SupplierAccountId = null;
            line.Supplier = null;
        }
    }

    private async Task PopulateAsync(PurchaseRequisitionEditViewModel model, PurchaseRequisition requisition, bool keepPosted = false)
    {
        var locations = await _locations.GetLocationsAsync();
        var currencies = await _currencyProvider.GetCurrenciesAsync(HttpContext.RequestAborted);

        if (requisition is not null && !keepPosted)
        {
            model.RequisitionId = requisition.ItemId;
            model.Title = requisition.Title;
            model.AccountId = requisition.AccountId;
            model.Currency = requisition.Currency;
            model.LocationId = requisition.LocationId;
            model.NeededBy = requisition.NeededBy?.ToDateTime(TimeOnly.MinValue);
            model.Note = requisition.Note;
            model.DemandTicket = requisition.Demand.Kind == TicketKind ? requisition.Demand.ToString() : null;
        }

        model.Requisition = requisition;
        model.RequisitionId ??= requisition?.ItemId;
        model.LocationId ??= locations[0].LocationId;
        model.Currency ??= await PurchaseCurrencyDefaults.GetAsync(_siteService, currencies);
        model.Locations = [.. locations.Where(location => location.OwnerKind is null).Select(location => new SelectListItem(location.Name, location.LocationId, location.LocationId == model.LocationId))];
        model.Currencies = currencies.ToSelectList(model.Currency) ?? [];
        model.Suppliers = _suppliers is null ? [] : [.. (await _suppliers.ListAsync(HttpContext.RequestAborted)).Select(supplier => new SelectListItem(supplier.Name, supplier.AccountId))];
        model.CanManage = await _authorizationService.AuthorizeAsync(User, ProcurementPermissions.ManageRequisitions);
        model.CanEdit = requisition is null || await _access.CanEditAsync(User, requisition);
        model.SearchEndpoint = Url.RouteUrl(StockItemSearchEndpoints.RouteName);
        model.AccountSearchEndpoint = Url.RouteUrl(AccountSearchRouteName);
        model.CanPickTicket = _recordDirectory?.GetSource(TicketKind) is not null;
        model.DemandUrl = requisition?.Demand is { IsEmpty: false } demand && demand.Kind == Invoicing.InvoicingConstants.EstimateReferenceType
            ? Url.Content($"~/Admin/estimates/Detail/{demand.Id}")
            : null;

        if (!string.IsNullOrEmpty(model.AccountId) && model.AccountSearchEndpoint is not null &&
            await _contentManager.GetAsync(model.AccountId, VersionOptions.Latest) is { } account)
        {
            model.AccountJson = JsonSerializer.Serialize(new[] { new { value = account.ContentItemId, text = account.DisplayText } });
        }
    }

    private static RouteValueDictionary FilterRouteValues(PurchaseRequisitionIndexOptions options, PagerParameters pagerParameters)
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
