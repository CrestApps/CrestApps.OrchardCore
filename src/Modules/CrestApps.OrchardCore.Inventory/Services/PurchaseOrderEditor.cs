using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// Reads the posted purchase order form into an order, and fills the form with an order and its choices.
/// </summary>
public sealed class PurchaseOrderEditor
{
    private readonly IPurchaseOrderStore _orders;
    private readonly IStockItemStore _items;
    private readonly IInventoryLocationService _locations;
    private readonly IProductCurrencyProvider _currencyProvider;
    private readonly ISiteService _siteService;
    private readonly INumberSequence _numberSequence;
    private readonly IClock _clock;
    private readonly ISupplierDirectory _suppliers;
    private readonly ISupplierPriceService _prices;

    internal readonly IStringLocalizer S;

    public PurchaseOrderEditor(
        IPurchaseOrderStore orders,
        IStockItemStore items,
        IInventoryLocationService locations,
        IProductCurrencyProvider currencyProvider,
        ISiteService siteService,
        INumberSequence numberSequence,
        IClock clock,
        IStringLocalizer<PurchaseOrderEditor> stringLocalizer,
        ISupplierDirectory suppliers = null,
        ISupplierPriceService prices = null)
    {
        _orders = orders;
        _items = items;
        _locations = locations;
        _currencyProvider = currencyProvider;
        _siteService = siteService;
        _numberSequence = numberSequence;
        _clock = clock;

        // Registered when the Accounts feature is on: a supplier can then be an account with a supplier part.
        _suppliers = suppliers;
        _prices = prices;
        S = stringLocalizer;
    }

    /// <summary>
    /// Starts a draft with the next number. It isn't saved.
    /// </summary>
    /// <param name="user">Who starts it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<PurchaseOrder> NewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        return new PurchaseOrder
        {
            ItemId = UniqueId.GenerateId(),
            Number = await PurchaseOrderRules.NewNumberAsync(_numberSequence, now, cancellationToken),
            Status = PurchaseOrderStatus.Draft,
            CreatedUtc = now,
            ModifiedUtc = now,
            OwnerId = user.FindFirstValue(ClaimTypes.NameIdentifier),
            Author = user.Identity?.Name,
        };
    }

    /// <summary>
    /// Saves the change of an order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task SaveAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
    {
        order.ModifiedUtc = _clock.UtcNow;
        await _orders.UpdateAsync(order, cancellationToken);
    }

    /// <summary>
    /// Reads the supplier, location, currency, date and note of the form into the order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="model">The form.</param>
    /// <param name="modelState">Where its errors go.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task ApplyDetailsAsync(PurchaseOrder order, PurchaseOrderEditViewModel model, ModelStateDictionary modelState, CancellationToken cancellationToken = default)
    {
        var supplierAccountGiven = await ApplySupplierAccountAsync(order, model, modelState, cancellationToken);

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
            modelState.AddModelError(nameof(model.Supplier), S["Enter who the stock is ordered from."]);
        }
    }

    /// <summary>
    /// Reads the lines of the form into the order, and prices them.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="model">The form.</param>
    /// <param name="modelState">Where its errors go.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task ApplyLinesAsync(PurchaseOrder order, PurchaseOrderEditViewModel model, ModelStateDictionary modelState, CancellationToken cancellationToken = default)
    {
        var before = SupplierPricing.Snapshot(order);
        var problems = await PurchaseOrderRules.ApplyLinesAsync(
            order,
            (model.Lines ?? []).Where(posted => posted is not null).Select(posted => new PurchaseOrderLineChange(posted.LineId, posted.Ordered, posted.UnitCost, posted.Remove)),
            model.AddStockItemIds,
            _items,
            cancellationToken);

        foreach (var problem in problems)
        {
            modelState.AddModelError(nameof(model.Lines), problem.Kind == PurchaseOrderLineProblemKind.Quantity
                ? S["Enter how many of {0} to order, or remove it.", problem.Line.Title]
                : S["A cost can't be negative."]);
        }

        // An item added starts at the supplier's price, and a quantity change follows the price list while the cost is
        // still the list's; a cost the buyer typed is kept.
        if (_prices is not null && problems.Count == 0)
        {
            await _prices.PriceOrderAsync(order, before, cancellationToken);
        }
    }

    /// <summary>
    /// Starts the order with what is low on stock at its location, at the supplier's prices.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="dateGiven">Whether the buyer chose when it's expected; otherwise the longest lead time decides.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task AddLowStockAsync(PurchaseOrder order, bool dateGiven, CancellationToken cancellationToken = default)
    {
        order.Lines = await PurchaseOrderRules.LowStockLinesAsync(_items, order.LocationId, cancellationToken);

        if (_prices is not null)
        {
            var pricing = await _prices.PriceOrderAsync(order, cancellationToken: cancellationToken);

            if (!dateGiven && pricing.LeadTimeDays is { } days)
            {
                order.ExpectedUtc = DateTime.SpecifyKind(_clock.UtcNow.Date.AddDays(days).AddHours(12), DateTimeKind.Utc);
            }
        }
    }

    /// <summary>
    /// Adds why a change of an ordered order is refused, if it is.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="outcome">What the change of its terms did.</param>
    /// <param name="modelState">Where the error goes.</param>
    public void AddError(PurchaseOrder order, PurchaseOrderOrderingOutcome outcome, ModelStateDictionary modelState)
    {
        switch (outcome)
        {
            case PurchaseOrderOrderingOutcome.RefusedWhilePending:
                modelState.AddModelError(string.Empty, S["This purchase order is waiting for approval: its supplier, currency and costs can't change until it's decided."]);
                break;
            case PurchaseOrderOrderingOutcome.RefusedAfterReceipt:
                modelState.AddModelError(string.Empty, S["This change needs an approval, but stock has already arrived for this purchase order. Cancel the rest and start another order instead."]);
                break;
            case PurchaseOrderOrderingOutcome.UnknownCurrency:
                modelState.AddModelError(nameof(PurchaseOrderEditViewModel.Currency), S["{0} is not one of the site's currencies. Choose another one.", order.Currency]);
                break;
        }
    }

    /// <summary>
    /// The name of the order's location.
    /// </summary>
    /// <param name="order">The order.</param>
    public async Task<string> LocationNameAsync(PurchaseOrder order)
        => (await _locations.GetLocationsAsync()).FirstOrDefault(entry => entry.LocationId == order.LocationId)?.Name ?? order.LocationId;

    /// <summary>
    /// Fills the form with the order and the choices of its fields.
    /// </summary>
    /// <param name="model">The form.</param>
    /// <param name="order">The order, or <see langword="null"/> for a new one.</param>
    /// <param name="keepPosted">Whether to keep what was posted instead of what the order has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task PopulateAsync(PurchaseOrderEditViewModel model, PurchaseOrder order, bool keepPosted = false, CancellationToken cancellationToken = default)
    {
        var locations = await _locations.GetLocationsAsync();
        var currencies = await _currencyProvider.GetCurrenciesAsync(cancellationToken);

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
        model.Suppliers = await _orders.ListSuppliersAsync(cancellationToken);
        model.SupplierAccounts = await _suppliers.GetSelectListAsync(model.SupplierAccountId, cancellationToken);

        if (order?.CanReceive == true)
        {
            var tracking = new Dictionary<string, StockTracking>(StringComparer.Ordinal);

            foreach (var line in order.Lines.Where(line => line.Outstanding > 0))
            {
                if (await _items.FindByIdAsync(line.StockItemId, cancellationToken) is { Tracking: not StockTracking.None } item)
                {
                    tracking[line.LineId] = item.Tracking;
                }
            }

            model.LineTracking = tracking;
        }
    }

    // A supplier account fills in the supplier's name, and its order e-mail when none is given. Returns false when the
    // account given is not a supplier, whose error is already added.
    private async Task<bool> ApplySupplierAccountAsync(PurchaseOrder order, PurchaseOrderEditViewModel model, ModelStateDictionary modelState, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.SupplierAccountId))
        {
            order.SupplierAccountId = null;

            return true;
        }

        var supplier = _suppliers is null ? null : await _suppliers.FindAsync(model.SupplierAccountId, cancellationToken);

        if (supplier is null)
        {
            modelState.AddModelError(nameof(model.SupplierAccountId), S["The account chosen is not a supplier."]);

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
}
